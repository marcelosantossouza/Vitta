from fastapi.testclient import TestClient

from app.config import Settings, get_settings
from app.llm import LlmClient, LlmUnavailableError
from app.main import app
from app.routers import social

client = TestClient(app)

BRAND = {"name": "ARG Corretora", "susep": "202012345", "siteUrl": "https://arg.exemplo"}
REQUEST = {
    "brand": BRAND,
    "tone": "Friendly",
    "hashtags": ["#argcorretora"],
    "slots": [
        {"date": "2026-12-07", "topicKind": "InsuranceType", "topicLabel": "Seguro de vida"},
        {"date": "2026-12-09", "topicKind": "Insurer", "topicLabel": "MAG Seguros"},
    ],
    "avoid": ["Seu futuro protegido"],
}


def _post(**overrides):
    base = {"headline": "Quem você ama merece tranquilidade", "subtitle": "Seguro de vida sob medida",
            "caption": "Texto.\n\nFale com a gente.", "google_summary": "Resumo.", "hashtags": ["seguro", "#vida", "#vida"],
            "compliance_notes": [" Confira o dado "], "photo_query": "  family   picnic park "}
    return {**base, **overrides}


def _fake(posts, captured=None):
    def fake_parse(self, system, prompt, output):
        if captured is not None:
            captured["system"], captured["prompt"] = system, prompt
        return output(posts=posts)
    return fake_parse


def test_offline_returns_503() -> None:
    app.dependency_overrides[get_settings] = lambda: Settings(anthropic_api_key=None)
    try:
        assert client.post("/v1/social/posts", json=REQUEST).status_code == 503
        rewrite = {"brand": BRAND, "post": {"topicKind": "General", "topicLabel": "x", "headline": "h", "caption": "c"}}
        assert client.post("/v1/social/rewrite", json=rewrite).status_code == 503
    finally:
        app.dependency_overrides.clear()


def test_generate_cleans_and_limits(monkeypatch) -> None:
    captured = {}
    long = _post(headline="H" * 200, caption="C" * 5000)
    monkeypatch.setattr(LlmClient, "enabled", property(lambda self: True))
    monkeypatch.setattr(LlmClient, "parse", _fake([long, _post(), _post()], captured))

    body = client.post("/v1/social/posts", json=REQUEST).json()

    assert len(body["posts"]) == 2
    first = body["posts"][0]
    assert len(first["headline"]) == social.HEADLINE_MAX
    assert len(first["caption"]) == social.CAPTION_MAX
    assert first["hashtags"] == ["#seguro", "#vida"]
    assert first["photoQuery"] == "family picnic park"
    assert first["complianceNotes"] == ["Confira o dado"]
    assert "/" in body["model"]
    assert "1. 2026-12-07 — tipo de seguro: Seguro de vida" in captured["prompt"]
    assert "MAG Seguros" in captured["prompt"] and "Seu futuro protegido" in captured["prompt"]
    assert "SUSEP" in captured["system"]


def test_generate_fails_when_ai_returns_fewer_posts(monkeypatch) -> None:
    monkeypatch.setattr(LlmClient, "enabled", property(lambda self: True))
    monkeypatch.setattr(LlmClient, "parse", _fake([_post()]))

    assert client.post("/v1/social/posts", json=REQUEST).status_code == 503


def test_llm_error_returns_503(monkeypatch) -> None:
    def boom(self, system, prompt, output):
        raise LlmUnavailableError("recusou")

    monkeypatch.setattr(LlmClient, "enabled", property(lambda self: True))
    monkeypatch.setattr(LlmClient, "parse", boom)

    assert client.post("/v1/social/posts", json=REQUEST).status_code == 503


def test_rewrite_uses_instruction(monkeypatch) -> None:
    captured = {}
    monkeypatch.setattr(LlmClient, "enabled", property(lambda self: True))
    monkeypatch.setattr(LlmClient, "parse", _fake([_post(headline="Novo título")], captured))

    body = client.post("/v1/social/rewrite", json={
        "brand": BRAND, "tone": "Formal", "instruction": "mais curto",
        "post": {"topicKind": "General", "topicLabel": "Planejamento", "headline": "Antigo", "caption": "Texto antigo"},
    }).json()

    assert body["post"]["headline"] == "Novo título"
    assert "mais curto" in captured["prompt"] and "Antigo" in captured["prompt"]
    assert "profissional" in captured["prompt"]


def test_too_many_slots_rejected() -> None:
    slots = [{"date": "2026-12-07", "topicKind": "General", "topicLabel": "x"}] * (social.MAX_SLOTS + 1)
    assert client.post("/v1/social/posts", json={**REQUEST, "slots": slots}).status_code == 422


def test_generate_prompt_marks_special_dates():
    req = social.GenerateRequest.model_validate({
        "brand": {"name": "Corretora X", "susep": "123"},
        "slots": [{"date": "2027-01-01", "topic_kind": "SpecialDate", "topic_label": "Ano Novo"}],
    })
    prompt = social.build_generate_prompt(req)
    assert "data comemorativa: Ano Novo" in prompt
    assert "Data comemorativa" in social.SYSTEM_PROMPT


def test_birthday_keeps_placeholders_and_avoids_used(monkeypatch) -> None:
    captured = {}
    messages = iter(["Feliz dia, {nome}! Abraço da {corretora}.", "Muitas alegrias hoje!", "  "])

    def fake_parse(self, system, prompt, output):
        captured["system"], captured["prompt"] = system, prompt
        return output(message=next(messages))

    monkeypatch.setattr(LlmClient, "enabled", property(lambda self: True))
    monkeypatch.setattr(LlmClient, "parse", fake_parse)

    first = client.post("/v1/social/birthday", json={"instruction": "mais curta", "avoid": ["Parabéns, {nome}!"]}).json()
    assert first["text"] == "Feliz dia, {nome}! Abraço da {corretora}."
    assert "mais curta" in captured["prompt"] and "Parabéns, {nome}!" in captured["prompt"]
    assert "{nome}" in captured["system"] and "{{" not in captured["system"]

    assert client.post("/v1/social/birthday", json={}).json()["text"] == "{nome}, Muitas alegrias hoje!"
    assert client.post("/v1/social/birthday", json={}).status_code == 503


def test_birthday_offline_returns_503() -> None:
    app.dependency_overrides[get_settings] = lambda: Settings(anthropic_api_key=None)
    try:
        assert client.post("/v1/social/birthday", json={}).status_code == 503
    finally:
        app.dependency_overrides.clear()
