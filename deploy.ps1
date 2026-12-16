<#
.SYNOPSIS
    Compila o app aqui, envia para o servidor CasaOS e sobe o container.

.EXAMPLE
    .\deploy.ps1 -User usuario -Server 192.168.0.10
#>
param(
    [Parameter(Mandatory, HelpMessage = "Usuário SSH do servidor CasaOS")]
    [string]$User,
    [Parameter(Mandatory, HelpMessage = "IP ou nome do servidor CasaOS")]
    [string]$Server,
    [string]$RemoteDir = "casaosmon"   # relativo à home do usuário
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

if (-not (Select-String -Path .env -Pattern '^NAS_PATH=\S' -Quiet)) {
    throw "Preencha NAS_PATH no arquivo .env antes do deploy (pasta do NAS no servidor)."
}

$target = "$User@$Server"
$package = Join-Path $env:TEMP "casaosmon.tar.gz"

Write-Host "1/4 Compilando (Release)..." -ForegroundColor Cyan
if (Test-Path publish) { Remove-Item -Recurse -Force publish }
# Sem -r/-a: publish portátil, roda em servidor amd64 ou arm64.
dotnet publish src/CasaOSMon/CasaOSMon.csproj -c Release -o publish -p:UseAppHost=false
if ($LASTEXITCODE -ne 0) { throw "Falha na compilação." }
if (-not (Test-Path publish/wwwroot/_framework/blazor.web.js)) {
    throw "O publish saiu sem _framework/blazor.web.js: a tela não atualizaria sozinha."
}

Write-Host "2/4 Empacotando..." -ForegroundColor Cyan
tar -czf $package Dockerfile .dockerignore docker-compose.yml .env publish
if ($LASTEXITCODE -ne 0) { throw "Falha ao criar o pacote." }

Write-Host "3/4 Enviando para $target..." -ForegroundColor Cyan
scp $package "${target}:/tmp/casaosmon.tar.gz"
if ($LASTEXITCODE -ne 0) { throw "Falha no envio (scp)." }

Write-Host "4/4 Subindo o container no servidor..." -ForegroundColor Cyan
# Usa sudo só se o usuário não for root. O -t permite o sudo pedir a senha.
$remote = @'
set -e
SUDO=$([ "$(id -u)" = 0 ] || echo sudo)
rm -rf ~/__DIR__/src ~/__DIR__/publish ~/__DIR__/global.json ~/__DIR__/CasaOSMon.slnx
mkdir -p ~/__DIR__
tar -xzf /tmp/casaosmon.tar.gz -C ~/__DIR__
rm /tmp/casaosmon.tar.gz
cd ~/__DIR__
$SUDO docker compose up -d --build
echo
echo '--- últimas linhas do log ---'
sleep 5
$SUDO docker logs --tail 15 casaos-monitor
'@.Replace("__DIR__", $RemoteDir).Replace("`r", "")

ssh -t $target $remote
if ($LASTEXITCODE -ne 0) { throw "Falha no servidor (veja a saída acima)." }

Remove-Item $package -ErrorAction SilentlyContinue
Write-Host "`nPronto: http://${Server}:8090" -ForegroundColor Green
