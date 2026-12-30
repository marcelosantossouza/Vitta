"""Textos dos posts das redes sociais da corretora (Instagram, Facebook e Google Meu Negocio).

A Vitta.API manda os espacos do calendario (data + assunto), a marca e o tom; aqui o LLM escreve titulo da arte,
subtitulo, legenda, resumo do Google e hashtags. O conteudo e regulado (SUSEP): o prompt proibe promessas, precos e
comparacoes, e o modelo devolve avisos quando algo merece conferencia. Nada e publicado sem aprovacao do corretor.
"""

from typing import Literal

from fastapi import APIRouter, Depends, HTTPException
from pydantic import BaseModel, ConfigDict, Field
from pydantic.alias_generators import to_camel

from app.config import Settings, get_settings
from app.llm import LlmChoice, LlmClient, LlmUnavailableError, Usage

router = APIRouter(prefix="/v1/social", tags=["social"])

# Limites da Vitta (iguais aos de SocialText na API). O modelo e instruido a respeitar; aqui so cortamos o excesso.
HEADLINE_MAX = 70
SUBTITLE_MAX = 120
CAPTION_MAX = 1800
GOOGLE_MAX = 1300
PHOTO_QUERY_MAX = 100
MAX_SLOTS = 30


class CamelModel(BaseModel):
    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True)


class Brand(CamelModel):
    name: str
    susep: str | None = None
    site_url: str | None = None
    city: str | None = None


class Slot(CamelModel):
    date: str
    topic_kind: Literal["Insurer", "InsuranceType", "General", "SpecialDate"]
    topic_label: str


class GenerateRequest(CamelModel):
    brand: Brand
    tone: Literal["Friendly", "Formal"] = "Friendly"
    hashtags: list[str] = []
    slots: list[Slot] = Field(min_length=1, max_length=MAX_SLOTS)
    # Titulos recentes: para nao repetir a mesma ideia.
    avoid: list[str] = []
    llm: LlmChoice | None = None


class GeneratedPost(CamelModel):
    headline: str
    subtitle: str | None = None
    caption: str
    google_summary: str
    hashtags: list[str] = []
    compliance_notes: list[str] = []
    # Busca para o banco de fotos (em ingles), ex.: "family picnic park".
    photo_query: str | None = None


class GenerateResponse(CamelModel):
    posts: list[GeneratedPost]
    model: str
    usage: Usage | None = None


class CurrentPost(CamelModel):
    topic_kind: Literal["Insurer", "InsuranceType", "General", "SpecialDate"]
    topic_label: str
    headline: str
    subtitle: str | None = None
    caption: str
    google_summary: str | None = None


class RewriteRequest(CamelModel):
    brand: Brand
    tone: Literal["Friendly", "Formal"] = "Friendly"
    hashtags: list[str] = []
    post: CurrentPost
    instruction: str | None = Field(default=None, max_length=500)
    llm: LlmChoice | None = None


class RewriteResponse(CamelModel):
    post: GeneratedPost
    model: str
    usage: Usage | None = None


class BirthdayRequest(CamelModel):
    """Sem nada do cliente: o nome entra depois, na Vitta.API, no lugar de {nome}."""

    tone: Literal["Friendly", "Formal"] = "Friendly"
    instruction: str | None = Field(default=None, max_length=500)
    avoid: list[str] = Field(default=[], max_length=10)
    llm: LlmChoice | None = None


class BirthdayResponse(CamelModel):
    text: str
    model: str
    usage: Usage | None = None


# Saida estruturada pedida ao LLM (snake_case: e o que o modelo ve no schema).
class _Post(BaseModel):
    headline: str
    subtitle: str
    caption: str
    google_summary: str
    hashtags: list[str]
    compliance_notes: list[str]
    photo_query: str


class _Batch(BaseModel):
    posts: list[_Post]


class _Birthday(BaseModel):
    message: str


SYSTEM_PROMPT = f"""Voce e redator de redes sociais de uma corretora de seguros de vida no Brasil. Escreve posts \
para Instagram, Facebook e Google Meu Negocio, em portugues do Brasil, para pessoas comuns.

Para cada post entregue:
- headline: titulo curto e forte para a ARTE (imagem), ate {HEADLINE_MAX} caracteres, sem hashtags nem emojis.
- subtitle: complemento da arte, ate {SUBTITLE_MAX} caracteres.
- caption: legenda do Instagram/Facebook, ate {CAPTION_MAX} caracteres, com paragrafos curtos, no maximo 3 emojis, \
citando o nome da corretora pelo menos uma vez, de forma natural (ex.: "Aqui na [nome da corretora], ..."), e terminando com um \
convite para conversar com a corretora pelo site ou pelo WhatsApp (ex.: "Fale com a [nome da corretora] pelo site ou pelo WhatsApp"). \
NUNCA escreva "link da bio" nem "link na bio". NAO escreva o endereco do site, as hashtags nem o registro SUSEP: \
a Vitta acrescenta o link do site, as hashtags e o SUSEP no final.
- google_summary: versao para o Google Meu Negocio, ate {GOOGLE_MAX} caracteres, sem hashtags e sem emojis, \
citando o nome da corretora.
- hashtags: de 3 a 6 hashtags em portugues, sem repetir as fixas da corretora.
- compliance_notes: avisos para o corretor conferir antes de aprovar (vazio se nao houver).
- photo_query: busca EM INGLES para um banco de fotos gratuito (Pixabay), de 2 a 5 palavras, descrevendo uma cena \
real e positiva que combine com o post. Ex.: seguro de vida -> "family picnic park"; acidentes pessoais -> \
"woman running park"; previdencia ou renda -> "couple planning finances home"; doencas graves -> "senior couple walking beach".

Regras da foto: pessoas comuns em momentos bons (familia, vida ativa, planejamento, cuidado). Nada de hospital, \
doenca, acidente, velorio, caixao, armas, dinheiro em especie, logotipos ou marcas.

Regras OBRIGATORIAS (conteudo regulado pela SUSEP e pelo Codigo de Defesa do Consumidor):
1. Conteudo educativo e honesto. Nunca prometa indenizacao, aprovacao, cobertura "total" ou "garantida": \
coberturas, carencias e exclusoes dependem das condicoes gerais de cada apolice.
2. Nao cite precos, valores, descontos, percentuais nem rentabilidade. Para previdencia, nao fale em rendimento.
3. Nao compare nem fale mal de seguradoras; nada de "o melhor" ou "o mais barato".
4. Ao falar de uma seguradora, cite apenas o nome e fatos gerais e conhecidos (ex.: atua com seguro de vida). \
Nao invente produtos, numeros, premios ou historia. Se nao tiver certeza, fale do tipo de seguro e de como o \
corretor ajuda a escolher.
5. Nao invente depoimentos, clientes, casos reais ou estatisticas. Se usar um dado, deixe-o generico \
("muitas familias") ou registre em compliance_notes que precisa de fonte.
6. Nao use medo excessivo nem sensacionalismo sobre morte ou doenca; fale de cuidado, planejamento e tranquilidade.
7. Nao peca dados pessoais (CPF, saude) nos comentarios.
8. Cada post deve ser diferente dos outros e dos titulos recentes informados.
9. Data comemorativa (Natal, Ano Novo, Dia das Maes...): post de homenagem e carinho da corretora, publicado no proprio dia. \
O titulo celebra a data (ex.: "Feliz Natal!"); fale de familia, gratidao e cuidado. Pode lembrar que a corretora esta por perto, \
sem vender produto. Em Outubro Rosa e Novembro Azul, incentive a prevencao e os exames, sem medo.
"""

BIRTHDAY_MAX = 600

BIRTHDAY_PROMPT = f"""Voce escreve a mensagem de aniversario que um corretor de seguros manda pelo WhatsApp para um cliente, \
em portugues do Brasil.

Regras:
- Use {{nome}} no lugar do nome do cliente (uma vez, no comeco) e {{corretora}} no lugar do nome da corretora (uma vez, no final). \
Escreva esses marcadores exatamente assim, com as chaves. Nao use nenhum outro marcador.
- De 2 a 4 frases curtas, ate {BIRTHDAY_MAX} caracteres, no maximo 2 emojis.
- So carinho e votos de felicidade: nao venda seguro, nao cite precos, coberturas, morte, doenca nem a idade do cliente.
- Nao suponha genero, familia, religiao nem profissao do cliente. Sem links e sem hashtags.
- Escreva algo diferente das mensagens ja usadas, com outra abertura e outra ideia.
"""

TONES = {
    "Friendly": "Tom proximo e acolhedor, frases simples, voce falando com a pessoa.",
    "Formal": "Tom profissional e sobrio, sem girias, ainda claro e humano.",
}

KIND_LABELS = {
    "Insurer": "seguradora parceira",
    "InsuranceType": "tipo de seguro",
    "General": "assunto geral",
    "SpecialDate": "data comemorativa",
}


def _brand_text(brand: Brand) -> str:
    parts = [f"Corretora: {brand.name}"]
    if brand.city:
        parts.append(f"Cidade: {brand.city}")
    if brand.site_url:
        parts.append(f"Site/pagina de contato: {brand.site_url}")
    return "\n".join(parts)


def build_generate_prompt(req: GenerateRequest) -> str:
    lines = [_brand_text(req.brand), TONES[req.tone]]
    if req.hashtags:
        lines.append("Hashtags fixas da corretora (nao repita): " + " ".join(req.hashtags))
    if req.avoid:
        lines.append("Titulos recentes (nao repita a ideia): " + " | ".join(req.avoid[:20]))
    lines.append(f"\nEscreva exatamente {len(req.slots)} posts, na ordem abaixo:")
    for i, slot in enumerate(req.slots, start=1):
        lines.append(f"{i}. {slot.date} — {KIND_LABELS[slot.topic_kind]}: {slot.topic_label}")
    return "\n".join(lines)


def build_rewrite_prompt(req: RewriteRequest) -> str:
    p = req.post
    lines = [
        _brand_text(req.brand),
        TONES[req.tone],
        f"Assunto: {KIND_LABELS[p.topic_kind]}: {p.topic_label}",
        "Post atual:",
        f"- headline: {p.headline}",
        f"- subtitle: {p.subtitle or ''}",
        f"- caption: {p.caption}",
        f"- google_summary: {p.google_summary or ''}",
    ]
    if req.hashtags:
        lines.append("Hashtags fixas da corretora (nao repita): " + " ".join(req.hashtags))
    instruction = (req.instruction or "").strip() or "Escreva uma versao nova e melhor, com outra abordagem."
    lines.append(f"\nPedido do corretor: {instruction}\nDevolva exatamente 1 post.")
    return "\n".join(lines)


def build_birthday_prompt(req: BirthdayRequest) -> str:
    lines = [TONES[req.tone]]
    if req.avoid:
        lines.append("Mensagens ja usadas (nao repita):\n" + "\n".join(f"- {' '.join(a.split())[:BIRTHDAY_MAX]}" for a in req.avoid))
    lines.append(f"\nPedido do corretor: {(req.instruction or '').strip() or 'Escreva uma mensagem nova.'}")
    return "\n".join(lines)


def _cut(text: str | None, limit: int) -> str:
    t = (text or "").strip()
    return t if len(t) <= limit else t[:limit].rstrip()


def _clean(post: _Post) -> GeneratedPost:
    tags = []
    for tag in post.hashtags:
        t = "#" + "".join(ch for ch in tag.lstrip("#") if ch.isalnum() or ch == "_")
        if len(t) > 1 and t.lower() not in (x.lower() for x in tags):
            tags.append(t)
    return GeneratedPost(
        headline=_cut(post.headline, HEADLINE_MAX),
        subtitle=_cut(post.subtitle, SUBTITLE_MAX) or None,
        caption=_cut(post.caption, CAPTION_MAX),
        google_summary=_cut(post.google_summary, GOOGLE_MAX),
        hashtags=tags[:6],
        compliance_notes=[n.strip() for n in post.compliance_notes if n.strip()][:5],
        photo_query=_cut(" ".join(post.photo_query.split()), PHOTO_QUERY_MAX) or None,
    )


def _client(settings: Settings, choice: LlmChoice | None) -> LlmClient:
    llm = LlmClient(settings, choice)
    if not llm.enabled:
        raise HTTPException(status_code=503, detail=f"IA em modo offline (sem chave para {llm.provider}).")
    return llm


@router.post("/posts", response_model=GenerateResponse, response_model_by_alias=True)
def generate(req: GenerateRequest, settings: Settings = Depends(get_settings)) -> GenerateResponse:
    llm = _client(settings, req.llm)
    try:
        batch = llm.parse(SYSTEM_PROMPT, build_generate_prompt(req), _Batch)
    except LlmUnavailableError as exc:
        raise HTTPException(status_code=503, detail=str(exc)) from exc
    posts = [_clean(p) for p in batch.posts if p.headline.strip() and p.caption.strip()]
    if len(posts) < len(req.slots):
        raise HTTPException(status_code=503, detail=f"A IA devolveu {len(posts)} de {len(req.slots)} posts.")
    return GenerateResponse(posts=posts[: len(req.slots)], model=f"{llm.provider}/{llm.model}", usage=llm.usage)


@router.post("/rewrite", response_model=RewriteResponse, response_model_by_alias=True)
def rewrite(req: RewriteRequest, settings: Settings = Depends(get_settings)) -> RewriteResponse:
    llm = _client(settings, req.llm)
    try:
        batch = llm.parse(SYSTEM_PROMPT, build_rewrite_prompt(req), _Batch)
    except LlmUnavailableError as exc:
        raise HTTPException(status_code=503, detail=str(exc)) from exc
    posts = [_clean(p) for p in batch.posts if p.headline.strip() and p.caption.strip()]
    if not posts:
        raise HTTPException(status_code=503, detail="A IA não devolveu o post.")
    return RewriteResponse(post=posts[0], model=f"{llm.provider}/{llm.model}", usage=llm.usage)


@router.post("/birthday", response_model=BirthdayResponse, response_model_by_alias=True)
def birthday(req: BirthdayRequest, settings: Settings = Depends(get_settings)) -> BirthdayResponse:
    """Mensagem de aniversario com {nome} e {corretora}."""
    llm = _client(settings, req.llm)
    try:
        result = llm.parse(BIRTHDAY_PROMPT, build_birthday_prompt(req), _Birthday)
    except LlmUnavailableError as exc:
        raise HTTPException(status_code=503, detail=str(exc)) from exc
    text = _cut(result.message, BIRTHDAY_MAX)
    if not text:
        raise HTTPException(status_code=503, detail="A IA não devolveu a mensagem.")
    if "{nome}" not in text.lower():
        text = "{nome}, " + text  # sem o marcador, a mensagem sairia sem o nome do cliente
    return BirthdayResponse(text=text, model=f"{llm.provider}/{llm.model}", usage=llm.usage)
