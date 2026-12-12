from fastapi.testclient import TestClient

from app.config import Settings, get_settings
from app.llm import LlmClient, LlmUnavailableError
from app.main import app

client = TestClient(app)

REQUEST = {"brokerName": "ARG Corretora", "facts": "Comissão de nov/2026: R$ 1.000,00\nSaídas: 2 (1 perda, 1 adiamento)"}


def _with_key():
    app.dependency_overrides[get_settings] = lambda: Settings(anthropic_api_key="x")


def teardown_function() -> None:
    app.dependency_overrides.clear()


def test_offline_returns_503() -> None:
    app.dependency_overrides[get_settings] = lambda: Settings(anthropic_api_key=None)
    assert client.post("/v1/portfolio/analysis", json=REQUEST).status_code == 503


def test_sends_facts_and_cleans_answer(monkeypatch) -> None:
    _with_key()
    captured = {}

    def fake_parse(self, system, prompt, output):
        captured["system"], captured["prompt"] = system, prompt
        return output(summary="  A carteira cresceu.\n\nUma saída é só adiamento.  ",
                      highlights=["  Comissão  subiu ", "Comissão subiu", ""] + [f"item {i}" for i in range(10)],
                      attention=["Cliente 1 concentra 40%"])

    monkeypatch.setattr(LlmClient, "parse", fake_parse)
    res = client.post("/v1/portfolio/analysis", json=REQUEST)

    assert res.status_code == 200
    body = res.json()
    assert body["summary"] == "A carteira cresceu.\n\nUma saída é só adiamento."
    assert body["highlights"][0] == "Comissão subiu" and len(body["highlights"]) == 6
    assert body["attention"] == ["Cliente 1 concentra 40%"]
    assert body["model"].startswith("anthropic/")
    assert "R$ 1.000,00" in captured["prompt"] and "ARG Corretora" in captured["prompt"]
    assert "ADIAMENTO" in captured["system"]


def test_llm_failure_returns_503(monkeypatch) -> None:
    _with_key()

    def boom(self, system, prompt, output):
        raise LlmUnavailableError("recusou")

    monkeypatch.setattr(LlmClient, "parse", boom)
    assert client.post("/v1/portfolio/analysis", json=REQUEST).status_code == 503
