# Contrato da API (v1)

Base: `/api`. JSON em camelCase. Enums trafegam como **string**. Datas `DateOnly` como `"yyyy-MM-dd"`,
`DateTimeOffset` em ISO 8601. Erros seguem ProblemDetails (`title`, `detail`, `status`, `errors`).

**Autenticação:** todos os endpoints exigem `Authorization: Bearer <token>`, exceto `POST /api/auth/login` e `/health`.
401 → token ausente/expirado (o client deve deslogar e mandar para o login).

## Auth

| Método | Rota | Corpo | Resposta |
|---|---|---|---|
| POST | `/auth/login` | `{ email, password }` | 200 `LoginResponse` · 401 |
| POST | `/auth/passkeys/login/options` → `/auth/passkeys/login` | `{ ticket, credential }` | 200 `LoginResponse` · 400 · 404 (sem login) |
| GET/POST/DELETE | `/auth/passkeys`, `/auth/passkeys/options`, `/auth/passkeys/{id}` | aparelhos do usuário | 200/201/204 |
| GET | `/auth/me` | — | 200 `UserDto` |

```ts
LoginResponse { accessToken: string; expiresAt: string; user: UserDto }
UserDto { id: string; name: string; email: string }
```

Usuário inicial em Development: `admin@vitta.local` / `Vitta@2026` (configurável em `Auth:SeedAdmin`).

## Dashboard

`GET /dashboard` → `DashboardDto`

```ts
DashboardDto {
  activeClients: number;          // clientes com ao menos 1 apólice ativa
  totalClients: number;
  activePolicies: number;
  monthlyPremiumTotal: number;    // soma do prêmio mensal das apólices ativas
  openProspects: number;          // estágio diferente de Won/Lost
  followUpsDue: ProspectDto[];    // nextFollowUpOn <= hoje e em aberto, ordenado por data
  prospectsByStage: { stage: ProspectStage; count: number }[];
  policiesByInsurer: { insurerId: string; insurerName: string; count: number; monthlyPremium: number }[];
  recentExits: PortfolioChangeDto[]; // últimas 10 saídas (type = Left) das importações
  lastImportAt: string | null;
}
```

## Clientes

| Método | Rota | Corpo | Resposta |
|---|---|---|---|
| GET | `/clients?search=&page=1&pageSize=20` | — | `PagedResult<ClientListItemDto>` |
| GET | `/clients/{id}` | — | `ClientDetailDto` · 404 |
| POST | `/clients` | `ClientInput & { cpf }` | 201 `{ id }` · 400 · 409 (CPF duplicado) |
| PUT | `/clients/{id}` | `ClientInput` | 204 · 404 |
| DELETE | `/clients/{id}` | — | 204 · 404 · 409 (possui apólices) |

```ts
PagedResult<T> { items: T[]; page: number; pageSize: number; totalCount: number; totalPages: number }
ClientInput { fullName: string; birthDate?: string|null; email?: string|null; phone?: string|null; notes?: string|null }
ClientListItemDto { id; fullName; cpf /* formatado 000.000.000-00 */; phone; email; activePolicyCount: number; monthlyPremium: number }
ClientDetailDto { id; fullName; cpf; birthDate; email; phone; notes; createdAt; policies: PolicyDto[] }
```

## Apólices

| Método | Rota | Corpo | Resposta |
|---|---|---|---|
| GET | `/policies?clientId=&insurerId=&status=&search=&page=1&pageSize=20` | — | `PagedResult<PolicyDto>` |
| POST | `/policies` | `{ clientId, insurerId, policyNumber, productName, monthlyPremium, issuedOn }` | 201 `{ id }` · 400 · 409 (número repetido na seguradora) |
| PUT | `/policies/{id}` | `{ productName, monthlyPremium }` | 204 |
| POST | `/policies/{id}/end` | `{ status: 'Cancelled'|'Lapsed'|'BrokerChanged', endedOn, reason? }` | 204 · 409 (não ativa) |
| POST | `/policies/{id}/reactivate` | — | 204 |

```ts
PolicyStatus = 'Active' | 'Cancelled' | 'Lapsed' | 'BrokerChanged'
PolicyDto { id; clientId; clientName; insurerId; insurerName; policyNumber; productName; monthlyPremium: number;
            issuedOn; status: PolicyStatus; endedOn: string|null; endReason: string|null }
```

## Prospecção

| Método | Rota | Corpo | Resposta |
|---|---|---|---|
| GET | `/prospects?stage=&search=` | — | `ProspectDto[]` |
| POST | `/prospects` | `ProspectInput` | 201 `{ id }` |
| PUT | `/prospects/{id}` | `ProspectInput` | 204 |
| POST | `/prospects/{id}/stage` | `{ stage, nextFollowUpOn?: string|null }` | 204 |
| POST | `/prospects/{id}/convert` | `{ cpf, birthDate?: string|null }` | 201 `{ clientId }` · 409 |
| DELETE | `/prospects/{id}` | — | 204 |

```ts
ProspectStage = 'New' | 'Contacted' | 'MeetingScheduled' | 'ProposalSent' | 'Won' | 'Lost'
ProspectInput { name: string; phone?; email?; source?; notes?; nextFollowUpOn?: string|null }
ProspectDto { id; name; phone; email; source; stage: ProspectStage; nextFollowUpOn: string|null; notes;
              convertedClientId: string|null; createdAt }
```

## Carteira (importação mensal)

| Método | Rota | Corpo | Resposta |
|---|---|---|---|
| GET | `/portfolio/imports` | — | `PortfolioImportDto[]` (mais recente primeiro) |
| GET | `/portfolio/imports/{id}` | — | `PortfolioImportDetailDto` |
| POST | `/portfolio/imports` | `multipart/form-data`: `insurerId`, `referenceMonth` (`yyyy-MM`), `file` (.xlsx ou .csv) | 201 `PortfolioImportDetailDto` · 400 · 409 (mês já importado) |
| DELETE | `/portfolio/imports/{id}` | — | 204 |
| GET | `/portfolio/occurrences?clientId=` | — | `PortfolioOccurrenceDto[]` (histórico do cliente) |
| POST | `/portfolio/occurrences` | `{ portfolioChangeId? \| clientId + policyId?, occurrence: OccurrenceInput }` | 201 `PortfolioOccurrenceDto` · 409 (saída já explicada) |
| PUT | `/portfolio/occurrences/{id}` | `OccurrenceInput` | 200 `PortfolioOccurrenceDto` |
| DELETE | `/portfolio/occurrences/{id}` | — | 204 (corretor/admin) |

**Ocorrências** explicam saídas e mudanças. Cada categoria diz se é **perda** ou **adiamento**:
migração de plano e alteração de apólice/convênio são adiamento (a receita volta, com mês previsto, valor esperado e
apólice nova); cancelamento, inadimplência, troca de corretor e falecimento são perda; "Outro" deixa escolher.
Marcada antes de importar (no cliente), a ocorrência é ligada à saída pelo CPF + seguradora + apólice, até 2 meses
antes ou 1 depois. `PortfolioImportDto` ganha `leftExplained` e `leftDeferred`; `PortfolioChangeDto.occurrence` traz o resumo.

### Dashboard da carteira

| Método | Rota | Corpo | Resposta |
|---|---|---|---|
| GET | `/portfolio/metrics?insurerId=&months=6\|12` | — | `PortfolioMetricsDto` (sem `insurerId` = todas; padrão 6 meses) |

Mesmos números da análise com IA: série mensal (prêmio, comissão, ticket médio, entradas, saídas em perda/adiamento/sem
explicação), saídas do mês por categoria, receita esperada do próximo mês, divisão por seguradora e produto, top 5
maiores/menores/mais antigos/mais novos e aniversários de apólice nos próximos 30 dias. Qualquer usuário da corretora.

### Análise da carteira com IA (só Administrador)

| Método | Rota | Corpo | Resposta |
|---|---|---|---|
| GET | `/portfolio/analyses` | — | `PortfolioAnalysisListItemDto[]` (mais recentes primeiro) |
| GET | `/portfolio/analyses/{id}` | — | `PortfolioAnalysisDto` (comentário + `metrics`) |
| POST | `/portfolio/analyses` | `{ sendEmail: boolean }` | 201 `PortfolioAnalysisDto` · 400 (sem carteira importada) |
| POST | `/portfolio/analyses/{id}/send` | `{ toAdmins: boolean, extraRecipients?: string[] }` | `PortfolioAnalysisDto` com `emailStatus`/`recipients` · 400 (sem destinatário ou e-mail inválido) · 404 |

Os números (`PortfolioMetricsDto`: evolução, ticket médio, perda x adiamento, receita esperada do próximo mês,
5 maiores/menores clientes, concentração por seguradora, aniversários) são calculados pela API; o serviço de IA
(`POST /v1/portfolio/analysis`) recebe só o texto dos números, com clientes anonimizados ("Cliente 1"), e devolve
`summary`, `highlights` e `attention`. Sem IA, a análise sai só com os números.
Envio automático (agendador por corretora): toda segunda a partir das 8h (Brasília) e 30 min depois da última
mudança (importação, ocorrência ou apólice), só para os usuários Administradores. Desliga em
`PUT /settings/notifications` com `analysisEmailEnabled: false`. Sem SMTP, a análise fica salva e o e-mail não sai.

```ts
OccurrenceInput { category: 'PlanMigration'|'PolicyChange'|'CancelledByClient'|'NonPayment'|'BrokerChange'|'Death'|'Other';
                  impact?: 'Loss'|'Deferral' /* só "Other" */; description?; referenceMonth? /* yyyy-MM-01 */;
                  expectedReturnMonth?; expectedRevenue?; replacementPolicyId?; replacementPolicyNumber? }
```

```ts
PortfolioChangeType = 'Entered' | 'Left' | 'Changed'
PortfolioImportDto { id; insurerId; insurerName; referenceMonth /* yyyy-MM-01 */; fileName; status; totalRows;
                     entered: number; left: number; changed: number; isFirstImport: boolean; createdAt }
PortfolioImportDetailDto extends PortfolioImportDto { changes: PortfolioChangeDto[] }
PortfolioChangeDto { id; importId; referenceMonth; insurerName; type: PortfolioChangeType; policyNumber; holderName;
                     holderCpf: string|null; detail: string|null; clientId: string|null /* cliente com mesmo CPF */ }
```

Colunas reconhecidas na planilha (cabeçalho na 1ª linha, sem diferenciar maiúsculas/acentos):
apólice/proposta/certificado (**obrigatória**), segurado/nome (**obrigatória**), cpf, produto/plano,
prêmio/valor, status/situação.

## Seguradoras

| Método | Rota | Corpo | Resposta |
|---|---|---|---|
| GET | `/insurers` | — | `InsurerDto[]` `{ id, code, name }` |
| POST | `/insurers` | `{ code, name }` | 201 `{ id }` · 409 |

## Modelos de planilha (templates) — entendidos pela IA

Um **modelo** descreve o layout de uma planilha recorrente (ex.: "Carteira MAG"): qual aba, em que linha está o
cabeçalho e qual coluna corresponde a cada campo do Vitta. É criado uma vez (a IA sugere, o usuário confere) e
reutilizado em toda importação.

```ts
ImportTemplateKind = 'Portfolio' | 'Prospects'
ColumnMapping { field: string; column: string }          // column = texto do cabeçalho na planilha
ImportFieldDto { field: string; label: string; required: boolean; multiple: boolean; description: string }
ImportTemplateDto { id; name; kind: ImportTemplateKind; insurerId: string|null; insurerName: string|null;
                    sheetName: string|null; headerRow: number /* 1 = primeira linha; 0 = sem cabeçalho */; columns: ColumnMapping[];
                    createdByAi: boolean; aiNotes: string|null; createdAt; lastUsedAt: string|null }
ImportTemplateInput { name; kind; insurerId?: string|null; sheetName?: string|null; headerRow: number;
                      columns: ColumnMapping[]; createdByAi?: boolean; aiNotes?: string|null }
SpreadsheetAnalysisDto {
  fileName: string;
  sheets: string[];              // abas do .xlsx ([] para .csv)
  sheetName: string|null;        // aba analisada
  rows: string[][];              // primeiras 25 linhas "cruas" da aba (para pré-visualizar e trocar a linha do cabeçalho)
  headerRow: number;             // sugerida (1-based; 0 = sem cabeçalho)
  columns: ColumnMapping[];      // sugestão de mapeamento (só colunas que existem na linha do cabeçalho)
  suggestedName: string;
  notes: string|null;            // observações da IA (ex.: "a coluna Situação usa ATIVO/CANCELADO")
  confidence: 'high'|'medium'|'low';
  analyzedBy: 'ai' | 'heuristic' // 'heuristic' = IA sem chave/indisponível; mapeamento por nomes conhecidos
}
```

Campos por tipo (servidos por `GET /import-templates/fields?kind=`):
- **Portfolio**: `policyNumber` (apólice), `holderName`* (segurado), `holderCpf`, `productName`, `monthlyPremium`,
  `status`, `startDate` (início da vigência), `city`, `competence` (competência do arquivo), `installment` (parcela),
  `commissionAmount`, `commissionRate`, `extras` (`multiple`: outras colunas guardadas como "Coluna: valor").
  Linhas com o mesmo nº da apólice (ex.: extrato de comissões da MAG, uma linha por cobertura) viram uma só: prêmio e
  comissão somados, produtos juntados com " + ". Colunas do produtor/corretor nunca são sugeridas como dados do cliente. Obrigatório também: `policyNumber` **ou** `holderCpf`. Sem nº da apólice,
  a linha é identificada por `"CPF 999.999.999-99 · dd/mm/aaaa"` (CPF + início da vigência) para comparar os meses.
- **Prospects**: `name`*, `phone`, `email`, `source`, `nextFollowUpOn`, `notes` (`multiple`: várias colunas viram "Coluna: valor" nas observações).

| Método | Rota | Corpo | Resposta |
|---|---|---|---|
| GET | `/import-templates?kind=` | — | `ImportTemplateDto[]` (ordenado por nome) |
| GET | `/import-templates/fields?kind=` | — | `ImportFieldDto[]` |
| GET | `/import-templates/{id}` | — | `ImportTemplateDto` · 404 |
| POST | `/import-templates/analyze` | `multipart/form-data`: `file`, `kind`, `sheetName?` | 200 `SpreadsheetAnalysisDto` · 400 |
| POST | `/import-templates` | `ImportTemplateInput` | 201 `{ id }` · 400 (campo obrigatório sem coluna) · 409 (nome repetido) |
| PUT | `/import-templates/{id}` | `ImportTemplateInput` | 204 · 400 · 404 · 409 |
| DELETE | `/import-templates/{id}` | — | 204 · 404 |

Carteira do mês ("tabela final"):
- `GET /portfolio/imports/{id}/rows` → `PortfolioRowDto[]` { id; displayId; policyNumber|null; holderName; holderCpf|null;
  productName|null; monthlyPremium|null; status|null; startDate|null; city|null; competence|null; installment|null;
  commissionAmount|null; commissionRate|null; coverages; extras|null; clientId|null } · 404.
- Comparação entre meses (funciona misturando fontes, ex.: outubro colado do site e novembro pelo extrato):
  1) nº da apólice; 2) CPF + início da vigência; 3) CPF do cliente (conjunto de apólices dele). Status e prêmio só
  são comparados quando os dois meses informam.
- Se a coluna de competência estiver mapeada e o arquivo for de outro mês → 400 `Portfolio.CompetenceMismatch`.

Importação com modelo:
- `POST /portfolio/imports` aceita também `templateId` (opcional). Com modelo, `insurerId` pode ser omitido se o
  modelo tiver seguradora. Sem modelo, continua a detecção automática pelos nomes de coluna.
- `POST /prospects/imports` — `multipart/form-data`: `file`, `templateId` → 200
  `ProspectImportResultDto { totalRows: number; created: number; skipped: number; messages: string[] }`.
  Cria prospects na etapa **Novo**; pula duplicados (mesmo e-mail, mesmo telefone ou mesmo nome sem contato).
- **Texto colado do site** (ex.: MAG, que não exporta planilha): o client envia o texto como arquivo
  `texto-colado.txt`. A API separa as células por TAB (ou por 2+ espaços), ignora linhas em branco e junta a célula
  que o navegador quebrou numa linha sozinha (ex.: "Ativo"). Sem linha de títulos, `headerRow = 0` e as colunas se
  chamam `"Coluna 1"`, `"Coluna 2"`... (pela posição). Ao importar com um modelo assim, a API confere o formato dos
  valores (CPF, data, valor, e-mail) e devolve 400 `ImportTemplate.LayoutChanged` se a ordem das colunas mudou.
- Se a planilha não tiver uma coluna obrigatória do modelo → 400 com `detail` explicando qual coluna faltou
  (o layout pode ter mudado: crie/ajuste o modelo).

## Redes sociais (`/social`)

Guia de configuração: [redes-sociais.md](redes-sociais.md). Tudo é da corretora do usuário logado.
Permissões: **Assistente** cria/edita; **Corretor** e **Admin** aprovam (`approve`, `unapprove`, `retry`); só **Admin**
salva preferências e conecta/desconecta contas.

```ts
SocialChannel = 'Facebook' | 'Instagram' | 'GoogleBusiness'
SocialNetwork = 'Meta' | 'Google'                       // Meta = Facebook + Instagram
SocialPostStatus = 'Draft' | 'Approved' | 'Publishing' | 'Published' | 'PartiallyPublished' | 'Failed' | 'Discarded' | 'Expired'
SocialPostInput { scheduledFor /* ISO */; topicKind: 'Insurer'|'InsuranceType'|'General'; topicLabel; insurerId|null;
                  headline /* ≤70 */; subtitle|null /* ≤120 */; caption /* ≤1800 */; googleSummary|null /* ≤1300 */;
                  hashtags: string[]; channels: SocialChannel[] }
SocialPostDto = SocialPostInput & { id; status; complianceWarnings: string[]; generatedBy|null; approvedAt|null; artVersion;
                  targets: { channel; status; attempts; nextAttemptAt; publishedAt; permalink; lastError }[];
                  finalCaption; finalGoogleText }   // final* = texto exato publicado (hashtags + rodapé SUSEP)
```

| Método | Rota | Corpo | Resposta |
|---|---|---|---|
| GET | `/social/settings` | — | assuntos, frequência, dias, horário, tom, hashtags, redes padrão, auto-geração + opções |
| PUT | `/social/settings` (Admin) | `{ insurerIds, insuranceTypes, generalTopics, postsPerWeek, weekdays, postTime "HH:mm", tone, hashtags, defaultChannels, autoGenerate, autoGenerateDays }` | 204 · 400 |
| GET | `/social/accounts` | — | `{ server: { tokenKey, publicUrl, meta, google, dryRun }, accounts[], checklist }` |
| POST | `/social/accounts/{Meta\|Google}/connect` (Admin) | `{ returnUrl }` | `{ authorizeUrl }` (o navegador vai para lá) |
| DELETE | `/social/accounts/{network}` (Admin) | — | 204 |
| GET / POST | `/social/accounts/requests/{id}` (Admin) | — / `{ optionId }` | opções (várias páginas/fichas) / 204 |
| GET | `/social/posts?from=&to=` | — | `SocialPostDto[]` |
| GET | `/social/posts/{id}` | — | `SocialPostDto` · 404 |
| POST | `/social/posts` | `SocialPostInput` | 201 `{ id }` |
| PUT | `/social/posts/{id}` | `SocialPostInput` | 204 (post aprovado volta a rascunho) |
| POST | `/social/posts/generate` | `{ from?: "yyyy-MM-dd", days?: 1..60 (padrão 14) }` | `string[]` ids criados · 400 `Social.SettingsRequired` / `Social.AiUnavailable` |
| POST | `/social/posts/{id}/rewrite` | `{ instruction? }` | 204 |
| POST | `/social/posts/{id}/approve` | — | 204 · 400 `Social.SusepRequired` / `Social.ChannelNotConnected` / `Social.ScheduledInPast` |
| POST | `/social/posts/{id}/unapprove` · `/discard` · `/retry` | — | 204 |
| GET | `/social/posts/{id}/art/{Feed\|Google}` | — | `image/png` (Feed 1080×1350, Google 1200×900) |
| POST | `/social/art/preview` | `{ headline, subtitle?, topicLabel?, variant? }` | `image/png` |

Públicas (sem login):
- `GET /social/oauth/{meta|google}/callback?code&state`: retorno do login da rede; redireciona para a tela de origem com
  `?redes=conectado|erro|escolher&pedido=`.
- `GET /public/social/media/{postId}/{arquivo}.png?v=&t=`: arte assinada (HMAC), usada pelo Instagram para baixar a imagem.

Publicação: um serviço em segundo plano roda a cada minuto, publica os posts aprovados que venceram, tenta de novo em
5 min / 30 min / 2 h quando a falha é temporária e expira os rascunhos vencidos.

## Configurações da corretora (administrador)

| Método | Rota | O que faz |
|---|---|---|
| `GET` `PUT` | `/settings/site` | Home da corretora; `homeTitle` e `homeSubtitle` vazios usam o título da captação e o texto padrão |
| `GET` `PUT` | `/settings/ai` | Consulta e liga/desliga a IA para a corretora (`{ "enabled": false }`). Desligada, os recursos de IA respondem 403 `Module.AiTurnedOff` |
| `GET` `PUT` | `/settings/client-mails` | E-mails automáticos de aniversário, Natal e Ano Novo |
| `POST` | `/settings/client-mails/test` | Manda um exemplo só para quem pediu (`{ "occasion": "Christmas" }`) |
| `GET` `POST` `DELETE` | `/social/calendar` | Endereço `.ics` da própria pessoa: consulta, cria/troca, desliga (qualquer perfil) |
| `GET` | `/public/calendar/{código}.ics` | A agenda, sem login |
| `GET` `POST` | `/public/mensagens/{código}/sair` | Página de descadastro; só o `POST` descadastra |
