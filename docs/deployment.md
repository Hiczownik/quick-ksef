# Deployment

QuickKsef runs at **https://quickksef.fileholder.app**, on the same server as FileHolder, with its own PostgreSQL.

```
Internet ──► FileHolder's Caddy (ports 80/443, HTTPS) ──► app container (API + Angular app) ──► db container (PostgreSQL)
             fileholder.app          → FileHolder            on FileHolder's network            only on QuickKsef's network
             quickksef.fileholder.app → QuickKsef
```

- **Two containers** (`docker-compose.prod.yml`). The ASP.NET Core API also serves the built Angular app (`Dockerfile`), so there's no separate web server. Neither container publishes a port: the app joins FileHolder's Docker network, where FileHolder's Caddy reaches it as `quickksef`; the database is only on QuickKsef's own network, so nothing else on the server can reach it.
- **Its own PostgreSQL**, not FileHolder's: the two projects can be deployed, restored or removed independently. The same image as FileHolder's database and QuickKsef's integration tests, pinned by digest.
- **Images are built on the developer's machine** and copied over SSH by `scripts/deploy.ps1`, like FileHolder's: no registry.

## One-time setup

### DNS and FileHolder's Caddy (done)

- An `A` and an `AAAA` record **quickksef.fileholder.app → the server** at Cloudflare, *DNS only* (grey cloud), like `fileholder.app`'s own records.
- FileHolder's `docker/caddy/Caddyfile` has a site block for QuickKsef (FileHolder PR #210); Caddy got the Let's Encrypt certificate when FileHolder was deployed. Until QuickKsef runs, the address answers 502.

### The server

The server has 4 GB; FileHolder's memory limits add up to about 2.3 GB. QuickKsef's are 384 MiB (app, uses ~90–130 MiB) and 256 MiB (database, uses ~40 MiB). Check what's free first, read-only:

```bash
free -m
docker stats --no-stream --format "table {{.Name}}\t{{.MemUsage}}"
```

Then:

```bash
sudo mkdir -p /opt/quickksef/backups && sudo chown -R "$USER" /opt/quickksef
cd /opt/quickksef
nano .env          # from .env.prod.example: POSTGRES_PASSWORD (openssl rand -hex 24), JWT_SIGNING_KEY (openssl rand -base64 48)
chmod 600 .env
```

`POSTGRES_PASSWORD` is used when the database is first created; keep it. Changing it in `.env` later doesn't change it in the existing database.

## Deploying

From this repository, on the developer's machine (the same SSH host as FileHolder's, e.g. `fileholder` in `~/.ssh/config`):

```powershell
scripts/deploy.ps1 -Server fileholder
```

It builds the image, copies it, starts the database (the first time: creates it), applies the migrations with the EF Core migration bundle from the new image, starts the new version and waits until it's healthy; if it isn't, it switches back to the previous version by itself. Migrations only add to the schema, so the previous version keeps working on it.

```powershell
scripts/deploy.ps1 -Server fileholder -Rollback   # back to the version before
```

## Backups

The server has OVHcloud's automatic backups (whole server, 7 days, as for FileHolder). On top of that, a nightly dump of just QuickKsef's database, kept for 14 days. Add with `crontab -e`:

```cron
15 3 * * * cd /opt/quickksef && docker compose -f docker-compose.prod.yml exec -T db pg_dump -U quickksef -Fc quickksef > backups/quickksef-$(date +\%F).dump && find backups -name '*.dump' -mtime +14 -delete
```

Restore one (stops the app meanwhile):

```bash
cd /opt/quickksef
docker compose -f docker-compose.prod.yml stop app
docker compose -f docker-compose.prod.yml exec -T db pg_restore -U quickksef -d quickksef --clean --if-exists < backups/quickksef-2026-12-01.dump
docker compose -f docker-compose.prod.yml start app
```

## Operating

| What | How (on the server, in /opt/quickksef) |
|---|---|
| Logs | `docker compose -f docker-compose.prod.yml logs -f app` (or `db`) |
| Status | `docker compose -f docker-compose.prod.yml ps`, `curl -s https://quickksef.fileholder.app/health` |
| Database health | `/health/ready` checks the database too; `/health` only the app |
| SQL console | `docker compose -f docker-compose.prod.yml exec db psql -U quickksef` |
| Deploy history | `cat deploy.log` |

## Known limits

- The Data Protection keys (which encrypt KSeF tokens) are stored in the same database without their own encryption. Protecting them with a certificate (`ProtectKeysWithCertificate`) is the next step.
- The public demo uses the Ministry's KSeF **TEST** environment: shared, not legally binding, data may be removed.
