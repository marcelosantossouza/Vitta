# Cobrança das assinaturas (Asaas)

O Vitta cobra as corretoras por um gateway de pagamento que fica atrás de uma interface (`IPaymentGateway`).
Hoje o gateway é o **Asaas** (Pix, boleto e cartão, e emite nota fiscal de serviço). Dá para trocar por outro (ex.: Stripe) sem mexer nas regras.

## Como funciona

- **Assinatura**: mensal ou anual (anual = paga 10 meses), com o valor do plano da corretora (preço de fundador e usuários extras incluídos).
  A corretora ativa em **Meu plano** (CPF/CNPJ + forma de pagamento) ou a equipe ativa no detalhe da corretora.
- **Implantação**: cobrança avulsa, uma vez só (valor do plano; a equipe pode mudar ao ativar).
- **Primeiro vencimento**: fim do teste grátis (se ainda estiver valendo) ou daqui a 3 dias.
- **Pagamento**: sempre na página do Asaas (link "Pagar" em Meu plano). O Vitta nunca vê dados de cartão.
- **Webhook** (`POST /api/billing/webhook`): pago, vencido, estornado, cancelado. O primeiro pagamento tira a corretora do teste grátis.
- **Inadimplência**: na fatura vencida aparece um aviso e sai um e-mail para os administradores. Passados os dias configurados (padrão: 10),
  o sistema fica **só leitura**: a corretora vê tudo, mas não grava. **Nenhum dado é apagado.** Pagou: volta na hora.
  A equipe da Vitta em "entrar como" continua podendo corrigir.
- **Cancelamento**: cancela no Asaas; a corretora fica só leitura (os dados ficam guardados).
- **Valor**: uma rotina diária ajusta o valor da assinatura quando o plano, os usuários extras ou o preço de fundador mudam.
- **Financeiro** (área da Vitta): receita recorrente, recebido no mês, em aberto, inadimplentes, cancelamentos e as regras.
- **Nota fiscal**: configurável no Financeiro (descrição do serviço, código municipal, ISS). Fica desligada até existir CNPJ.

## Variáveis do `.env` (só no servidor)

| Variável | O que é |
|---|---|
| `ASAAS_API_KEY` | Chave da API (Asaas > Integrações > Chave de API). Sem ela, nada é cobrado. |
| `ASAAS_WEBHOOK_TOKEN` | Texto longo inventado por você; o mesmo vai no webhook do painel do Asaas. |
| `ASAAS_ENVIRONMENT` | `sandbox` (testes, padrão) ou `production`. |

Sem `ASAAS_API_KEY`: em desenvolvimento e nos testes o Vitta usa um **gateway simulado** (Financeiro > "Simular pagamento");
em produção a cobrança fica desligada e a área da Vitta > Saúde avisa.

## Passo a passo

1. Crie uma conta no **sandbox** do Asaas (https://sandbox.asaas.com) e gere a chave de API.
2. No `.env` do servidor: `ASAAS_API_KEY=<chave do sandbox>`, `ASAAS_ENVIRONMENT=sandbox`, `ASAAS_WEBHOOK_TOKEN=<texto longo>`.
   Gere o token com `openssl rand -hex 24`.
3. No painel do Asaas (Integrações > Webhooks): URL `https://<seu domínio>/api/billing/webhook`, o mesmo token, eventos de **cobranças** e **assinaturas**, fila ativada.
4. Publique (`scripts/deploy.sh`) e confira em área da Vitta > Saúde: "Asaas em sandbox".
5. Teste: ative a assinatura de uma corretora de teste, pague a fatura no sandbox (o Asaas tem botão para simular o pagamento) e veja a fatura mudar para "Paga".
6. Para cobrar de verdade: conta de produção aprovada (precisa de CNPJ para nota fiscal), troque a chave e `ASAAS_ENVIRONMENT=production`, refaça o webhook com o domínio de produção.

## Nota fiscal

Quando houver CNPJ: configure a prefeitura no painel do Asaas (Notas fiscais), depois ligue em área da Vitta > Financeiro > Nota fiscal
(descrição, código do serviço municipal e ISS). A nota é pedida ao Asaas quando o pagamento entra; se o Asaas recusar, o pagamento vale
do mesmo jeito e a auditoria registra o erro para emitir pelo painel.
