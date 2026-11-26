# Deployment

QuickKsef runs at **https://quickksef.fileholder.app**, on the same server as FileHolder, with its database in Azure SQL.

```
Internet ──► FileHolder's Caddy (ports 80/443, HTTPS) ──► quickksef container (API + Angular app) ──► Azure SQL (serverless, free)
             fileholder.app          → FileHolder
             quickksef.fileholder.app → QuickKsef
```

- **One container.** The ASP.NET Core API also serves the built Angular app (`Dockerfile`), so there's no separate web server. It publishes no ports: it joins FileHolder's Docker network, and FileHolder's Caddy reaches it as `quickksef`.
- **The database sleeps.** Azure SQL's free offer gives 100,000 vCore-seconds a month (about 55 hours at the smallest size) and pauses the database when it's idle. In production the job queue lives in memory, the health check doesn't touch the database, and startup doesn't wait for it (decisions.md). The first visit after a pause waits about a minute while the database wakes up.
- **Images are built on the developer's machine** and copied over SSH by `scripts/deploy.ps1`, like FileHolder's: no registry.

## One-time setup

### 1. Azure SQL database (free offer)

1. Create an Azure account (https://azure.microsoft.com/free). A card is needed to verify identity; the free database costs nothing as long as step 3 below says *auto-pause*.
2. In the portal: **Azure SQL → Create → SQL database**. Apply the **free offer** in the banner at the top.
   - Resource group: `quickksef` (new). Database name: `quickksef`.
   - Server: new, a unique name, location **Poland Central**, authentication **SQL authentication** (choose an admin login and a strong password).
3. **Behavior when the free limit is reached: "Auto-pause the database until next month".** Never choose "Continue using database for additional charges": that's the setting that would bill you.
4. **Networking:** public endpoint; add a firewall rule for the **server's public IP address** only. Leave "Allow Azure services" off.
5. After it's created: **Connection strings → ADO.NET (SQL authentication)**. Put in the password and keep `Connection Timeout=60` (see `.env.prod.example`).

### 2. DNS

Add an `A` record **quickksef.fileholder.app → the server's IP address** at the DNS provider of fileholder.app (the same settings as the `fileholder.app` record, e.g. the same proxy mode). Do this **before** step 3: Caddy asks Let's Encrypt for a certificate as soon as it knows the name, and that only works once DNS points at the server.

### 3. FileHolder's Caddy

FileHolder's `docker/caddy/Caddyfile` gets a site block for QuickKsef (a pull request in the FileHolder repository). Deploy FileHolder once with it (its `scripts/deploy.ps1` copies the Caddyfile and restarts Caddy). Until QuickKsef runs, that address answers 502.

### 4. The server

The server has 4 GB; FileHolder's memory limits add up to about 2.3 GB. Check what's actually free first, read-only:

```bash
free -m
docker stats --no-stream --format "table {{.Name}}\t{{.MemUsage}}"
```

QuickKsef uses about 130 MiB (measured after sending to KSeF and generating PDFs); its limit is 384 MiB.

Then:

```bash
sudo mkdir -p /opt/quickksef && sudo chown "$USER" /opt/quickksef
cd /opt/quickksef
nano .env          # from .env.prod.example: connection string, JWT key (openssl rand -base64 48)
chmod 600 .env
```

## Deploying

From this repository, on the developer's machine (the same SSH host as FileHolder's, e.g. `fileholder` in `~/.ssh/config`):

```powershell
scripts/deploy.ps1 -Server fileholder
```

It builds the image, copies it, applies the database migrations (EF Core migration bundle from the new image), starts the new version and waits until it's healthy; if it isn't, it switches back to the previous version by itself. Migrations only add to the schema, so the previous version keeps working on it.

```powershell
scripts/deploy.ps1 -Server fileholder -Rollback   # back to the version before
```

## Operating

| What | How (on the server, in /opt/quickksef) |
|---|---|
| Logs | `docker compose -f docker-compose.prod.yml logs -f app` |
| Status | `docker compose -f docker-compose.prod.yml ps`, `curl -s https://quickksef.fileholder.app/health` |
| Database health | `/health/ready` (wakes the database: don't point a monitor at it) |
| Deploy history | `cat deploy.log` |
| Free compute left this month | Azure portal → the database → Compute + storage / Metrics |

## Known limits

- The first request after the database paused waits for it to wake up (up to about a minute); EF Core retries the connection meanwhile.
- The Data Protection keys (which encrypt KSeF tokens) are stored in the same database without their own encryption; Azure encrypts the database at rest. Protecting them with a certificate (`ProtectKeysWithCertificate`) is the next step.
- The public demo uses the Ministry's KSeF **TEST** environment: shared, not legally binding, data may be removed.
