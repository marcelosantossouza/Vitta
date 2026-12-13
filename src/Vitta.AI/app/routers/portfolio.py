from fastapi import APIRouter, Depends, HTTPException
from pydantic import BaseModel, ConfigDict, Field
from pydantic.alias_generators import to_camel

from app.config import Settings, get_settings
from app.llm import LlmChoice, LlmClient, LlmUnavailableError, Usage

router = APIRouter(prefix="/v1/portfolio", tags=["portfolio"])


class CamelModel(BaseModel):
    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True)


class SummarizeRequest(CamelModel):
    insurer_name: str
    reference_month: str
    changes: list[str]
    llm: LlmChoice | None = None


class SummarizeResponse(CamelModel):
    summary: str


SYSTEM_PROMPT = (
    "Voce e assistente de um corretor de seguros de vida no Brasil. "
    "Resuma em portugues, de forma objetiva, as mudancas de carteira do mes, "
    "destacando clientes que sairam (possivel troca de corretor) e acoes sugeridas."
)


@router.post("/summarize", response_model=SummarizeResponse, response_model_by_alias=True)
def summarize(req: SummarizeRequest, settings: Settings = Depends(get_settings)) -> SummarizeResponse:
    llm = LlmClient(settings, req.llm)
    fallback = SummarizeResponse(
        summary=f"{len(req.changes)} mudanca(s) na carteira {req.insurer_name} em {req.reference_month}."
    )
    if not llm.enabled:
        return fallback
    prompt = f"Seguradora: {req.insurer_name}\nMes: {req.reference_month}\nMudancas:\n" + "\n".join(
        f"- {c}" for c in req.changes
    )
    try:
        return SummarizeResponse(summary=llm.complete(SYSTEM_PROMPT, prompt))
    except LlmUnavailableError:
        return fallback


# ---------- Analise da carteira (e-mail aos administradores) ----------
# A Vitta.API calcula todos os numeros e manda em texto; aqui o LLM so comenta. Clientes chegam anonimizados.

SUMMARY_MAX = 2500
ITEM_MAX = 300
ITEMS_MAX = 6
FACTS_MAX = 20000


class AnalysisRequest(CamelModel):
    broker_name: str
    facts: str = Field(min_length=1, max_length=FACTS_MAX)
    llm: LlmChoice | None = None


class _Analysis(BaseModel):
    summary: str
    highlights: list[str] = []
    attention: list[str] = []


class AnalysisResponse(CamelModel):
    summary: str
    highlights: list[str]
    attention: list[str]
    model: str
    usage: Usage | None = None


ANALYSIS_PROMPT = (
    "Voce e um analista que ajuda o dono de uma corretora de seguros de vida no Brasil a entender a carteira dele. "
    "Recebe numeros JA CALCULADOS pelo sistema. Regras:\n"
    "- Use SOMENTE os numeros fornecidos. Nao recalcule, nao arredonde de outro jeito, nao invente valores, datas ou nomes.\n"
    "- Clientes aparecem como 'Cliente 1', 'Cliente 2'...: mantenha assim.\n"
    "- Separe sempre PERDA REAL de ADIAMENTO: adiamento (ex.: migracao de plano, alteracao de apolice) nao e perda; "
    "a receita volta, as vezes maior. Se houver receita esperada no proximo mes, diga que a receita deve subir.\n"
    "- Saidas sem explicacao merecem acao: sugira que o corretor marque a ocorrencia ou contate o cliente.\n"
    "- Concentracao: se uma seguradora ou poucos clientes pesam muito, comente o risco.\n"
    "- Tom direto, em portugues do Brasil, sem jargao. Nada de promessas.\n"
    "Devolva: summary (2 a 4 paragrafos curtos sobre o que parece estar acontecendo), highlights (ate 5 frases curtas "
    "com o que foi bem ou mudou) e attention (ate 5 pontos de atencao com acao sugerida)."
)


def _trim(text: str, limit: int) -> str:
    text = " ".join(text.split()) if "\n" not in text else text.strip()
    return text if len(text) <= limit else text[: limit - 1].rstrip() + "…"


def _items(values: list[str]) -> list[str]:
    seen: list[str] = []
    for v in values:
        item = _trim(" ".join(v.split()), ITEM_MAX)
        if item and item not in seen:
            seen.append(item)
    return seen[:ITEMS_MAX]


@router.post("/analysis", response_model=AnalysisResponse, response_model_by_alias=True)
def analysis(req: AnalysisRequest, settings: Settings = Depends(get_settings)) -> AnalysisResponse:
    llm = LlmClient(settings, req.llm)
    if not llm.enabled:
        raise HTTPException(status_code=503, detail=f"IA em modo offline (sem chave para {llm.provider}).")
    prompt = f"Corretora: {req.broker_name}\n\nNumeros da carteira:\n{req.facts}"
    try:
        result = llm.parse(ANALYSIS_PROMPT, prompt, _Analysis)
    except LlmUnavailableError as exc:
        raise HTTPException(status_code=503, detail=str(exc)) from exc
    summary = _trim(result.summary, SUMMARY_MAX)
    if not summary:
        raise HTTPException(status_code=503, detail="A IA não devolveu o comentário.")
    return AnalysisResponse(
        summary=summary,
        highlights=_items(result.highlights),
        attention=_items(result.attention),
        model=f"{llm.provider}/{llm.model}",
        usage=llm.usage,
    )
