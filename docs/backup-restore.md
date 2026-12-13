# Backup e teste de restauração

## O que já roda sozinho

- O contêiner `backup` (docker-compose.prod.yml) faz um `pg_dump` completo todo dia às 03:00 (Brasília) em `./backups/vitta-AAAA-MM-DD-HHMM.sql.gz`.
- Guarda 14 dias (`BACKUP_KEEP_DAYS`). Com `RCLONE_REMOTE` configurado, também copia para a nuvem (veja `deploy/backup/README.md`).
- A API lê a pasta (montada só para leitura em `/backups`) e mostra o último backup em **Área da Vitta > Saúde**.

## Teste de restauração (faça uma vez por mês e antes de cada mudança grande)

No servidor, na pasta do projeto:

```sh
./scripts/restore-test.sh                     # backup mais recente
./scripts/restore-test.sh backups/vitta-2026-12-13-0300.sql.gz   # um arquivo específico
```

O script:

1. sobe um Postgres **temporário** (o banco de produção não é tocado);
2. restaura o arquivo inteiro e para no primeiro erro;
3. conta corretoras, usuários, clientes e apólices;
4. grava o resultado em `backups/restore-test.json` e apaga o Postgres temporário.

A tela **Saúde** mostra a data e o resultado do último teste e avisa quando passou de 35 dias.

## Restaurar de verdade (perdeu o banco)

> Pare a API antes, para ninguém gravar durante a restauração.

```sh
docker compose -f docker-compose.prod.yml stop api
docker compose -f docker-compose.prod.yml exec -T postgres psql -U vitta -d postgres -c "DROP DATABASE vitta WITH (FORCE);" -c "CREATE DATABASE vitta OWNER vitta;"
gunzip -c backups/vitta-AAAA-MM-DD-HHMM.sql.gz | docker compose -f docker-compose.prod.yml exec -T postgres psql -q -v ON_ERROR_STOP=1 -U vitta -d vitta
docker compose -f docker-compose.prod.yml start api
```

Guarde também uma cópia do `.env` fora do servidor: sem `SOCIAL_TOKEN_KEY`, as corretoras precisam reconectar as redes sociais; sem `JWT_KEY`, todos precisam entrar de novo.
