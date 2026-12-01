<#
.SYNOPSIS
    Deploys this checkout to the production server (docs/deployment.md), or rolls the server back.
.DESCRIPTION
    Modeled on FileHolder's scripts/deploy.ps1, which runs on the same server.
    1. Checks: no uncommitted changes (unless -AllowDirty); the server has Docker Compose, its .env, and
       FileHolder's network (QuickKsef runs behind FileHolder's Caddy).
    2. Builds the quickksef image here, tagged with the commit (e.g. quickksef:4d38afc).
    3. Copies it to the server over SSH (docker save, gzip, scp, docker load), with docker-compose.prod.yml.
       No registry: the image is built here and only ever copied.
    4. On the server: applies the database migrations with the new image's migration bundle, points
       QUICKKSEF_VERSION in .env at the new tag, remembers the old one, and runs docker compose up --wait.
       If the new version doesn't come up healthy, it switches back to the old one by itself.
       Migrations are applied first and only add to the schema, so the previous version still runs on it.
    5. Checks the public /health, keeps the new and the previous image, removes older ones, logs to deploy.log.
    -Rollback switches the server back to the version before the current one, without building anything.
    The server is an SSH destination, best a Host in ~/.ssh/config (the same as FileHolder's).
.EXAMPLE
    scripts/deploy.ps1 -Server fileholder
.EXAMPLE
    scripts/deploy.ps1 -Server fileholder -Rollback
#>
# Named parameters only: a stray value must not land in -RemoteDir or -SiteUrl by its position.
[CmdletBinding(PositionalBinding = $false)]
param(
    # The SSH destination: a Host from ~/.ssh/config, or user@address.
    [string]$Server = $env:QUICKKSEF_SERVER,
    # Where the production files live on the server.
    [string]$RemoteDir = '/opt/quickksef',
    # The public address, checked after the deploy. Empty skips that check (e.g. before DNS points at the server).
    [string]$SiteUrl = 'https://quickksef.fileholder.app',
    # Switch back to the previous version instead of deploying.
    [switch]$Rollback,
    # Deploy even with uncommitted changes; the tag then isn't quite what runs.
    [switch]$AllowDirty
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$image = 'quickksef'
$healthTimeoutSeconds = 180

if (-not $Server) { throw 'Say which server: -Server <ssh host>, or set QUICKKSEF_SERVER.' }

function Write-Step([string]$text) { Write-Host "==> $text" -ForegroundColor Cyan }

# Docker, ssh and git report progress on stderr, which Windows PowerShell 5.1 would turn into terminating errors;
# their exit codes say whether they failed.
function Invoke-Native([string]$what, [scriptblock]$command) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & $command } finally { $ErrorActionPreference = $previous }
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE)." }
}

# Runs a bash script on the server. It goes over as a file with LF line endings and runs from there: passed as an
# argument it would depend on how Windows PowerShell 5.1 quotes native arguments.
function Invoke-Remote([string]$what, [string]$script) {
    $local = [IO.Path]::GetTempFileName()
    $remote = "/tmp/quickksef-deploy-$([guid]::NewGuid().ToString('N')).sh"
    try {
        $text = "set -eu`n" + ($script -replace "`r`n", "`n") + "`n"
        [IO.File]::WriteAllText($local, $text, (New-Object Text.UTF8Encoding $false))
        Invoke-Native "$what (copying the step)" { scp -q $local "${Server}:$remote" }
        Invoke-Native $what { ssh $Server "bash $remote; status=`$?; rm -f $remote; exit `$status" }
    }
    finally {
        Remove-Item $local -ErrorAction SilentlyContinue
    }
}

Push-Location $root
try {
    Write-Step "Checking the server ($Server)"
    Invoke-Remote 'Checking the server' @"
command -v docker >/dev/null || { echo 'Docker is not installed on the server.' >&2; exit 2; }
docker compose version >/dev/null || { echo 'The Docker Compose plugin is not installed on the server.' >&2; exit 2; }
mkdir -p '$RemoteDir'
test -f '$RemoteDir/.env' || { echo 'No $RemoteDir/.env on the server: make it from .env.prod.example first (docs/deployment.md).' >&2; exit 3; }
network=`$(grep '^FILEHOLDER_NETWORK=' '$RemoteDir/.env' | cut -d= -f2 || true)
docker network inspect "`${network:-fileholder_default}" >/dev/null 2>&1 || { echo "FileHolder's network `${network:-fileholder_default} doesn't exist: is FileHolder running?" >&2; exit 3; }
"@

    if ($Rollback) {
        Write-Step 'Rolling back to the previous version'
        Invoke-Remote 'Rolling back' @"
cd '$RemoteDir'
test -s .previous-version || { echo 'No previous version recorded: nothing to roll back to.' >&2; exit 4; }
previous=`$(cat .previous-version)
current=`$(grep '^QUICKKSEF_VERSION=' .env | cut -d= -f2)
sed -i "s/^QUICKKSEF_VERSION=.*/QUICKKSEF_VERSION=`$previous/" .env
echo "`$current" > .previous-version
docker compose -f docker-compose.prod.yml up -d --wait --wait-timeout $healthTimeoutSeconds
echo "`$(date -u +%FT%TZ) rollback `$current -> `$previous" >> deploy.log
echo "Rolled back from `$current to `$previous."
"@
        return
    }

    Write-Step 'Checking this checkout'
    $tag = (git rev-parse --short=7 HEAD).Trim()
    $dirty = git status --porcelain
    if ($dirty -and -not $AllowDirty) {
        throw "There are uncommitted changes, which the deploy would include under commit $tag. Commit or stash them, or pass -AllowDirty."
    }
    Write-Host "Deploying $image`:$tag"

    Write-Step 'Building the image'
    Invoke-Native 'Building the image' { docker build -t "${image}:$tag" . }

    Write-Step 'Copying the image and the compose file to the server'
    $archive = Join-Path ([IO.Path]::GetTempPath()) "$image-$tag.tar.gz"
    try {
        Invoke-Native 'Saving the image' { docker save "${image}:$tag" -o ($archive -replace '\.gz$', '') }
        # Compressed here with .NET, so the script needs no gzip on Windows.
        $tar = $archive -replace '\.gz$', ''
        $in = [IO.File]::OpenRead($tar)
        $out = [IO.File]::Create($archive)
        $gzip = New-Object IO.Compression.GZipStream($out, [IO.Compression.CompressionLevel]::Optimal)
        try { $in.CopyTo($gzip) } finally { $gzip.Dispose(); $out.Dispose(); $in.Dispose(); Remove-Item $tar }
        Invoke-Native 'Copying the image' { scp -q $archive "${Server}:$RemoteDir/image.tar.gz" }
        Invoke-Native 'Copying the compose file' { scp -q docker-compose.prod.yml "${Server}:$RemoteDir/docker-compose.prod.yml" }
    }
    finally {
        Remove-Item $archive -ErrorAction SilentlyContinue
    }

    Write-Step 'Migrating the database and starting the new version'
    Invoke-Remote 'Deploying on the server' @"
cd '$RemoteDir'
gunzip -c image.tar.gz | docker load
rm -f image.tar.gz

previous=`$(grep '^QUICKKSEF_VERSION=' .env | cut -d= -f2 || true)

# The database first (created with its volume on the first deploy), then the new image's migration bundle with the
# server's connection string (from .env, via compose).
QUICKKSEF_VERSION=$tag docker compose -f docker-compose.prod.yml up -d --wait db
QUICKKSEF_VERSION=$tag docker compose -f docker-compose.prod.yml run --rm --no-deps --entrypoint sh app \
    -c './efbundle --connection "`$ConnectionStrings__Database"'

if grep -q '^QUICKKSEF_VERSION=' .env; then
    sed -i "s/^QUICKKSEF_VERSION=.*/QUICKKSEF_VERSION=$tag/" .env
else
    echo "QUICKKSEF_VERSION=$tag" >> .env
fi

if ! docker compose -f docker-compose.prod.yml up -d --wait --wait-timeout $healthTimeoutSeconds; then
    echo 'The new version did not come up healthy.' >&2
    docker compose -f docker-compose.prod.yml logs --tail 50 app >&2 || true
    if [ -n "`$previous" ]; then
        echo "Switching back to `$previous." >&2
        sed -i "s/^QUICKKSEF_VERSION=.*/QUICKKSEF_VERSION=`$previous/" .env
        docker compose -f docker-compose.prod.yml up -d --wait --wait-timeout $healthTimeoutSeconds || true
    fi
    exit 5
fi

if [ -n "`$previous" ] && [ "`$previous" != '$tag' ]; then echo "`$previous" > .previous-version; fi

# Keep the new and the previous image; older ones only take disk space.
docker images '$image' --format '{{.Tag}}' | grep -vxF -e '$tag' -e "`${previous:-none}" | xargs -r -I{} docker rmi '${image}:{}' || true
echo "`$(date -u +%FT%TZ) deploy `${previous:-none} -> $tag" >> deploy.log
echo "Running $tag."
"@

    if ($SiteUrl) {
        Write-Step "Checking $SiteUrl"
        $response = Invoke-WebRequest -Uri "$SiteUrl/health" -UseBasicParsing -TimeoutSec 30
        if ($response.StatusCode -ne 200) { throw "$SiteUrl/health answered $($response.StatusCode)." }
        Write-Host "$SiteUrl is up ($tag)." -ForegroundColor Green
    }
}
finally {
    Pop-Location
}
