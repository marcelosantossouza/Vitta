# Redes sociais: como configurar

O postador publica no **Instagram**, no **Facebook** e no **Google Meu Negócio** de cada corretora.
A IA escreve os rascunhos, a Vitta monta a arte com a marca da corretora e **nada é publicado sem aprovação**.

A configuração tem duas partes. Ninguém precisa colar token à mão:

| Quem | O quê | Quantas vezes |
|---|---|---|
| **Equipe Vitta** (servidor) | Cria **um** app na Meta e **um** projeto no Google Cloud e coloca as chaves no `.env` | Uma vez, para todas as corretoras |
| **Administrador da corretora** (no app) | Em *Configurações → Redes sociais*, clica em **Conectar** e entra com o login da rede | Uma vez por corretora (e para reconectar, se pedir) |

---

## Parte 1. Equipe Vitta: servidor (uma vez)

### 1.1 Chave de cifra dos tokens

As autorizações das redes ficam no banco **cifradas** (AES-256-GCM). Gere a chave uma vez:

```bash
openssl rand -base64 32
```

Coloque o valor em `SOCIAL_TOKEN_KEY` no `.env` do servidor.

> **Guarde essa chave junto com o backup do `.env`.** Se ela for perdida ou trocada, os tokens
> guardados deixam de abrir e **todas as corretoras precisam clicar em Reconectar**. Nenhum post
> é perdido, só fica parado até reconectar.

### 1.2 Endereço público

A Meta e o Google precisam acessar a Vitta pela internet:

- o **retorno do login** (OAuth) volta sempre no domínio principal: `https://{VITTA_DOMAIN}/api/social/oauth/meta/callback` e `.../google/callback`;
- o **Instagram baixa a arte** por um link público assinado: `https://{VITTA_DOMAIN}/api/public/social/media/...`.

Por isso o domínio precisa ter HTTPS válido (o Caddy já cuida disso). No `docker-compose.prod.yml`, o
`Social__PublicBaseUrl` já é `https://${VITTA_DOMAIN}`.

### 1.3 App da Meta (Instagram + Facebook)

1. Entre em <https://developers.facebook.com> com a conta da equipe Vitta → **Meus apps → Criar app**.
2. Tipo/caso de uso: **Empresa** (*Business*), ligado ao Business Manager da Vitta.
3. Adicione o produto **Login do Facebook para Empresas** (*Facebook Login for Business*).
   - Em *Configurações*, **URIs de redirecionamento do OAuth válidos**:
     `https://{VITTA_DOMAIN}/api/social/oauth/meta/callback`
   - Deixe ligado *Login do OAuth do cliente* e *Login do OAuth da Web*; *Forçar HTTPS* ligado.
4. Em **Configurações do app → Básico**, copie o **ID do app** e a **Chave secreta do app** para o `.env`:
   `META_APP_ID` e `META_APP_SECRET`. Preencha também *URL da política de privacidade* e *Domínios do app*
   (exigidos na revisão).
5. Permissões usadas (peça todas na **Análise do app** / *App Review*):

   | Permissão | Para quê |
   |---|---|
   | `pages_show_list` | Listar as páginas que a pessoa administra |
   | `pages_read_engagement` | Ler dados básicos da página (nome, Instagram ligado) |
   | `pages_manage_posts` | Publicar no Facebook |
   | `instagram_basic` | Ler o perfil do Instagram ligado à página |
   | `instagram_content_publish` | Publicar no Instagram |
   | `business_management` | Acessar páginas que estão num Business Manager |

6. **Verificação da empresa** (*Business Verification*) e **Análise do app**: obrigatórias para publicar
   em páginas de outras pessoas. A Meta pede um vídeo mostrando o fluxo: login → escolher página → criar
   post → aprovar → post publicado. Use o modo simulado (abaixo) para gravar o passo a passo do app e
   uma conta de teste para a parte da publicação. Leva de alguns dias a algumas semanas.
7. **Antes da aprovação**, o app fica em *modo de desenvolvimento*: só funciona para quem estiver em
   **Funções do app → Testadores/Administradores**. Dá para testar com a própria corretora piloto
   adicionando o Facebook do administrador dela como testador.

### 1.4 Projeto do Google Cloud (Google Meu Negócio)

1. Em <https://console.cloud.google.com>, crie o projeto **Vitta**.
2. **APIs e serviços → Biblioteca**: ative
   - *My Business Account Management API*
   - *My Business Business Information API*
   - *Google My Business API* (v4, usada para publicar as novidades)
3. Essas APIs exigem **liberação de acesso**: preencha o formulário de acesso à Business Profile API
   (*GBP API access request*, link na documentação "Business Profile APIs → Prerequisites"). Enquanto não
   for liberado, a cota fica em 0 e a conexão falha com erro 403/429.
4. **Tela de permissão OAuth**: tipo *Externo*, nome *Vitta*, e-mail de suporte, domínio `{VITTA_DOMAIN}`,
   política de privacidade. Escopo: `https://www.googleapis.com/auth/business.manage`.
   Enquanto o app estiver em *Teste*, só os **usuários de teste** cadastrados conseguem conectar, e o
   Google pede a **verificação do app** para publicar para todos.
5. **Credenciais → Criar credenciais → ID do cliente OAuth → Aplicativo da Web**:
   - *URIs de redirecionamento autorizados*: `https://{VITTA_DOMAIN}/api/social/oauth/google/callback`
6. Copie o **ID do cliente** e a **Chave secreta** para o `.env`: `GOOGLE_CLIENT_ID` e `GOOGLE_CLIENT_SECRET`.

### 1.5 Banco de fotos (Pixabay)

A arte pode ter uma foto real em destaque (a foto fica limpa em cima e o texto num painel embaixo), combinando com o assunto (ex.: família no parque para
seguro de vida). As fotos vêm do [Pixabay](https://pixabay.com/api/docs/), que é grátis, libera uso
comercial e não exige crédito ao autor (o Vitta mostra o crédito no editor mesmo assim).

1. Crie uma conta em pixabay.com e, logado, abra <https://pixabay.com/api/docs/>: a chave aparece na seção *Parameters* (`key`).
2. Coloque a chave em `PIXABAY_API_KEY` no `.env` do servidor e reinicie a API.
   No computador (dev): `dotnet user-secrets set "Social:Photos:PixabayApiKey" "SUA_CHAVE" --project src/Vitta.API`.

O limite grátis é de 100 buscas por minuto. O Pixabay pede que a imagem seja guardada e não usada pelo link
dele: o Vitta já baixa a foto escolhida e guarda no banco, então a arte não depende do Pixabay.

**Pexels** continua como alternativa (`PEXELS_API_KEY`), mas pausou a emissão de chaves novas em dezembro de 2026.
Com as duas chaves, as buscas usam o Pixabay; posts antigos com foto do Pexels continuam funcionando enquanto a chave dele existir.
Sem nenhuma chave, os posts usam a arte só com a cor da marca.

> Não usamos o Unsplash porque as regras dele exigem mostrar a foto pelo link deles (*hotlink*), e a
> Vitta precisa guardar a imagem para o Instagram baixar.

Em desenvolvimento: `Social__Photos__PexelsApiKey=<chave> npm run api`.

### 1.6 Variáveis do `.env`

```dotenv
# Redes sociais (docs/redes-sociais.md)
SOCIAL_TOKEN_KEY=            # openssl rand -base64 32  (guarde no backup!)
META_APP_ID=
META_APP_SECRET=
GOOGLE_CLIENT_ID=
GOOGLE_CLIENT_SECRET=
SOCIAL_DRY_RUN=false         # true = simula (não publica de verdade)
PEXELS_API_KEY=              # fotos dos posts (opcional)
```

Depois: `docker compose -f docker-compose.prod.yml up -d api`.

Tudo é opcional: sem as chaves de uma rede, o botão **Conectar** dela aparece desabilitado com o aviso
"Ainda não ativado no servidor da Vitta". O resto do sistema funciona normalmente, e as
corretoras já podem gerar e revisar posts.

### 1.7 Modo simulado (`Social__DryRun=true`)

Para testar ou gravar o vídeo da revisão sem as redes de verdade: o **Conectar** volta direto
"conectado" com uma página/perfil fictícios, e a publicação marca os posts como publicados sem sair
nada. O calendário mostra a faixa *Modo simulado*. Em desenvolvimento (`appsettings.Development.json`)
ele já vem ligado.

---

## Parte 2. Administrador da corretora: no app

Tudo está em **Configurações → Redes sociais**, com checklist e um guia passo a passo:

1. **Antes de começar** (checklist):
   - **Registro SUSEP** em *Configurações → Site*. É obrigatório: vai no rodapé da arte e de toda
     legenda, e sem ele nenhum post é aprovado.
   - **Logo** e **cor principal** em *Site* (a arte usa as duas).
   - **Nome da corretora** em *Página de captação*.
2. **Preparar as contas** (uma vez, fora da Vitta):
   - **Instagram**: precisa ser conta **profissional** (*Empresa* ou *Criador*) e estar **ligada a uma
     Página do Facebook** (no app do Instagram: *Configurações → Conta → Compartilhar em outros apps*, ou
     na Página: *Configurações → Contas vinculadas → Instagram*).
   - **Facebook**: quem conecta precisa ser **administrador da Página** (ou ter acesso total pelo Business
     Manager).
   - **Google**: quem conecta precisa ser **proprietário ou administrador** do perfil da empresa no Google.
3. **Conectar**: clique em **Conectar** no cartão da rede, entre com o login da própria rede e autorize.
   Se você administra mais de uma página ou endereço, a Vitta pergunta qual usar.
4. **Assuntos e frequência**: escolha os tipos de seguro, as seguradoras do catálogo, os assuntos
   gerais, quantos posts por semana, os dias, o horário (Brasília), o tom e as hashtags fixas.
5. Abra **Redes sociais** no menu: **Gerar posts**, revise, edite e **aprove**. Quem aprova: corretor ou
   administrador. Assistentes podem editar.
6. **Foto**: cada post gerado já vem com uma foto sugerida pela IA. No editor, **Trocar foto** mostra
   6 opções e uma busca livre; **Sem foto** volta para a arte só com a cor. Trocar a foto de um post
   aprovado tira a aprovação. Para desligar as fotos, desmarque **Usar fotos nos posts** nas preferências.

A Vitta **não vê nem guarda a senha** da rede, só a autorização (cifrada). Para cancelar, use
**Desconectar** na Vitta e, se quiser, remova o app "Vitta" nas configurações da rede.

---

## Como funciona a publicação

- A cada minuto, o servidor publica os posts **aprovados** cujo horário chegou.
- Cada rede é independente: se o Instagram falhar e o Facebook sair, o post fica *Publicado em parte*.
- Falha temporária (rede fora do ar, limite de uso): nova tentativa em **5 min, 30 min e 2 h**. Depois
  disso o post aparece como *Falhou*, com o motivo e o botão **Tentar de novo**.
- Autorização vencida ou revogada: a conta fica **Precisa reconectar**, um aviso aparece no calendário
  e em Configurações, e os posts daquela rede esperam a reconexão.
- Rascunho cujo horário passa sem aprovação **expira** (não é publicado). É só escolher outra data e aprovar.
- Enquanto o post não saiu em nenhuma rede, a arte segue o desenho e a marca atuais, sem precisar reabrir; depois de publicado, fica a que saiu.
- A arte é gravada no momento da aprovação. Editar o texto depois tira a aprovação, para que ninguém
  publique uma versão que não foi revisada.
- Opcional: **gerar rascunhos automaticamente** (uma vez por dia, mantendo N dias à frente). Continuam
  precisando de aprovação.

### Tokens

| Rede | Validade | O que a Vitta faz |
|---|---|---|
| Facebook/Instagram | Token da página sem prazo (vem do token longo do usuário) | Cai se a pessoa trocar a senha, sair da página ou remover o app: pede **Reconectar** |
| Google | Token de acesso de 1 h + *refresh token* | Renova sozinho; se o Google revogar, pede **Reconectar** |

## Problemas comuns

| Mensagem / sintoma | Causa provável | O que fazer |
|---|---|---|
| "Nenhuma Página do Facebook encontrada nesta conta" | A pessoa não é admin da página ou não marcou a página na tela de permissão | Reconectar e marcar a página (e o Instagram) na tela da Meta |
| Facebook conecta mas o Instagram não aparece | Instagram não é profissional ou não está ligado à página | Ver o passo 2 da Parte 2 e reconectar |
| "Nenhuma ficha do Google Meu Negócio encontrada nesta conta" | A conta não administra nenhum perfil, ou o acesso à API ainda não foi liberado | Conferir o perfil em business.google.com; equipe Vitta: conferir o formulário de acesso |
| Erro 403 / cota no Google | API não liberada (cota 0) | Seção 1.4, passo 3 |
| "O app não está disponível" na Meta | App em modo de desenvolvimento | Adicionar a pessoa como testadora ou concluir a Análise do app |
| Todas as corretoras pedindo Reconectar ao mesmo tempo | `SOCIAL_TOKEN_KEY` trocada ou perdida | Restaurar a chave do backup (ou pedir que reconectem) |
| Instagram falha com erro de mídia | Instagram não conseguiu baixar a arte | Conferir se `https://{VITTA_DOMAIN}` está acessível de fora com HTTPS válido |

## Segurança (resumo técnico)

- Tokens cifrados com AES-256-GCM e chave derivada (HKDF) de `Social__TokenKey`. O banco sozinho não abre os tokens.
- O `state` do OAuth é cifrado e assinado (corretora, usuário, rede, endereço de volta, validade de 15 min),
  e o endereço de volta só pode ser o domínio da própria corretora.
- Chamadas à Meta levam `appsecret_proof`.
- O link público da arte é assinado (HMAC) por post e versão da arte, então não dá para listar artes alheias.
- Tudo é separado por corretora (`TenantId`).

## WhatsApp do próprio corretor (sem API paga)

O WhatsApp entra como um canal **manual** dos posts ("WhatsApp (você envia)"): não precisa conectar conta nem chave.

- **Posts:** marque WhatsApp no post e aprove. No dia, ele aparece em **Para enviar hoje no WhatsApp**, no topo de *Redes e WhatsApp*.
  O botão **Enviar no WhatsApp** abre, no celular, o compartilhar do sistema com a arte e o texto (o corretor escolhe a lista de transmissão,
  grupo, conversas ou o Status). No computador, a arte é baixada, o texto copiado e o WhatsApp Web abre com o texto. O envio fica registrado.
- **Enviar para clientes (um a um):** no post aprovado, abre a conversa de cada cliente (`wa.me`, telefone do cadastro, sem salvar contato) com o
  texto pronto. O corretor toca em enviar, volta e confirma "Enviei"; o WhatsApp não informa o Vitta se a mensagem saiu. O progresso fica salvo
  por post e cliente e entra no histórico. Quem não quer mensagens ou está sem celular fica fora, e telefone repetido recebe uma vez.
  Sugestão de pausa em 30 envios por dia (cautela nossa, não regra publicada pelo WhatsApp). Reabrir o post zera a fila.
- **Miniatura:** `wa.me` não leva imagem, então a mensagem começa com o link da página pública do post (`/api/public/p/{código}`), que tem as
  etiquetas `og:` e uma miniatura própria em JPEG (foto na imagem toda e título grande, montada na hora; prévia na aba **WhatsApp** do editor). O final do link (`?a=`) muda com a arte, porque o WhatsApp guarda a miniatura de cada endereço. Só funciona com `Social__PublicBaseUrl` acessível pela internet (em localhost não aparece miniatura).
  A caixa **Incluir prospects** acrescenta, depois dos clientes, os prospects em aberto com celular (primeiro quem pediu contato). Telefone que já é de cliente não repete, quem não quer mensagens fica de fora e o envio entra no histórico do prospect.
- **Aniversários:** os clientes com data de nascimento aparecem no calendário. Cada um tem o cartão com a cor e o logo da corretora e a
  mensagem pronta (modelo editável pelo administrador com `{nome}`, `{corretora}` e `{idade}`). O envio fica no histórico do cliente e não repete no ano.
- **Aniversário: texto e foto novos:** no cartão, **Gerar texto com IA** escreve outra mensagem (pedido opcional, ex.: "mais curta") só para aquele
  envio. O nome do cliente não vai para a IA: ela devolve `{nome}` e o Vitta preenche. **Trocar foto** busca no banco de imagens, **Outra foto**
  sorteia e **Sem foto** deixa só a cor da marca. Texto e foto escolhidos valem enquanto a janela está aberta.
- **Datas especiais:** Ano Novo, Dia da Mulher, Páscoa, Dia das Mães, Dia dos Pais, Dia do Cliente, Outubro Rosa, Dia das Crianças,
  Novembro Azul e Natal aparecem no calendário; um toque cria o post com o título sugerido.
- **Posts e datas especiais: texto e foto novos:** **Gerar texto com IA** e **Trocar foto** ficam no topo do editor. Post novo é salvo como
  rascunho antes; post que já saiu vira uma cópia em rascunho; post aprovado volta para rascunho. O texto por IA exige o módulo no plano.
- **LGPD:** "não quer receber mensagens" por cliente bloqueia o envio.
- **Ninguém vê ninguém:** a tela explica como montar uma **lista de transmissão** (Android e iPhone) ou um **canal**. Grupo comum mostra todos para todos.
- O Vitta não automatiza o WhatsApp (robôs e WhatsApp Web automatizado levam a bloqueio do número): o envio é sempre um toque do corretor.
- **Falecimento:** cliente com ocorrência de falecimento não aparece nos aniversários e não recebe nada.

## Mensagens automáticas por e-mail (#17)

Em *Configurações → Mensagens aos clientes* (só administradores), **desligado por padrão**: aniversário, Natal (24 e 25/12) e Ano Novo (31/12 e 01/01).

- **Quem recebe:** cliente com e-mail válido, que aceita mensagens e sem ocorrência de falecimento. Uma mensagem por cliente, ocasião e ano,
  **somando os canais**: quem já foi parabenizado pelo WhatsApp não recebe o e-mail.
- **Remetente:** o servidor de e-mail da Vitta (`Email__*`), com o nome da corretora; a resposta vai para o "Responder para" dela.
- **Ritmo:** começa no horário escolhido e para às 21h; até 10 por corretora por minuto e 400 por dia somando todas (`ClientMail.DailyLimit`).
  Confira o limite diário do seu provedor. O que não couber no dia de um aniversário não sai depois.
- **Falhas:** endereço recusado aparece na tela e não é tentado de novo; servidor com problema espera 30 minutos.
- **Descadastro (LGPD):** link no rodapé e botão "Cancelar inscrição" do Gmail/Outlook. Vale também para o WhatsApp.
- Precisa de `Email__*` e do endereço público (`Social__PublicBaseUrl` ou `Email__AppUrl`).
- **SMS ficou de fora:** é pago por mensagem e o WhatsApp já cobre quem não tem e-mail.

## Agenda no Google ou no iPhone (#26)

Em *Redes sociais e WhatsApp → Ver no Google Agenda*, cada pessoa cria um endereço `.ics` secreto (`/api/public/calendar/{código}.ics`) com
aniversários (só primeiro nome e idade), datas especiais e posts com WhatsApp aprovados. É só leitura e o Google leva horas para atualizar.
Trocar ou desligar o endereço derruba o anterior; usuário desativado ou corretora suspensa também. Quem não quer mensagens não aparece.
A ligação direta com a conta Google (gravar eventos na hora) exigiria a verificação do aplicativo pelo Google e ficou para depois.
