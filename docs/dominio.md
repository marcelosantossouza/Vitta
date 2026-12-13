# Trocar o domínio do Vitta

O domínio não está fixo no código: tudo vem do `.env` do servidor. Hoje o Vitta roda em um endereço provisório; quando o domínio próprio for comprado (ex.: `usevitta.com.br`), siga este roteiro.

## 1. DNS (no registro do domínio, ex.: Registro.br)

| Tipo | Nome | Valor |
|---|---|---|
| A | `@` (ou o subdomínio escolhido, ex.: `app`) | IP do servidor (`129.158.246.62`) |
| A | `*` (curinga: `*.usevitta.com.br`) | o mesmo IP |

O curinga faz cada corretora abrir em `<corretora>.usevitta.com.br`. Espere o DNS propagar (`dig +short usevitta.com.br` e `dig +short teste.usevitta.com.br` devem mostrar o IP).

## 2. `.env` do servidor (`~/vitta/.env`)

```
VITTA_DOMAIN=usevitta.com.br
# TENANCY_BASE_DOMAIN=            # só se as corretoras ficarem em outro domínio; vazio = o mesmo de VITTA_DOMAIN
SMTP_FROM=vitta.corretoras@gmail.com   # troque se criar um e-mail no domínio novo
```

`VITTA_DOMAIN` alimenta sozinho: certificado HTTPS (Caddy), CORS, links dos e-mails (`Email__AppUrl`), links das propostas, endereço de cada corretora e o retorno do login das redes sociais.

## 3. Serviços externos que guardam o endereço

- **Meta (Facebook/Instagram)**: no app, troque o *URI de redirecionamento do OAuth* para `https://usevitta.com.br/api/social/oauth/meta/callback` e o domínio do app (ver `docs/redes-sociais.md`).
- **Google (YouTube)**: em *URIs de redirecionamento autorizados*, `https://usevitta.com.br/api/social/oauth/google/callback`.
- **Asaas**: em Integrações > Webhooks, URL `https://usevitta.com.br/api/billing/webhook` (o token continua o mesmo; ver `docs/cobranca.md`).
- **Google Analytics** (se usar): adicione o domínio novo à propriedade.

## 4. Publicar

Backup primeiro e depois o deploy, como em `docs/publish-oracle.doc`. O Caddy emite o certificado do domínio novo no primeiro acesso.

## 5. Conferir

- `https://usevitta.com.br` abre a tela de entrada; `/precos` e `/cadastro` funcionam.
- `https://<corretora>.usevitta.com.br` abre o site da corretora.
- Um e-mail de teste (área da Vitta > E-mail) chega com links no domínio novo.
- Uma proposta enviada tem o link no domínio novo.
- Corretoras com **domínio próprio** cadastrado em Configurações > Site continuam funcionando (só o DNS delas aponta para o IP).

O endereço antigo para de funcionar depois da troca; avise as corretoras e atualize links já enviados (propostas em aberto podem ser reenviadas pela área da Vitta).

## Restauração do backup

O teste de restauração está em `docs/backup-restore.md` (script `scripts/restore-test.sh`). Rode uma vez antes de vender e depois de cada mudança grande no banco.
