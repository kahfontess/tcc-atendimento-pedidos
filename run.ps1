param([ValidateSet('Run','Build','Test')][string]$Action='Run')
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$nodeCommand=Get-Command node -ErrorAction SilentlyContinue
$nodePath=if($nodeCommand){$nodeCommand.Source}else{$null}
if(!$nodePath -or [version]((& $nodePath --version).TrimStart('v')) -lt [version]'22.12.0'){
    $bundledNode=Join-Path $env:USERPROFILE '.cache\codex-runtimes\codex-primary-runtime\dependencies\node\bin\node.exe'
    if(Test-Path -LiteralPath $bundledNode){$nodePath=$bundledNode}else{throw 'Instale Node.js 24 LTS (ou 22.12+) e abra novamente o terminal.'}
}
$npmCommand=Get-Command npm -ErrorAction Stop
$npmCli=Join-Path (Split-Path $npmCommand.Source) 'node_modules\npm\bin\npm-cli.js'
if(!(Test-Path -LiteralPath $npmCli)){throw 'Instalação do npm não encontrada. Instale Node.js com npm.'}
if(!(Test-Path -LiteralPath 'client\node_modules')){
    Push-Location client
    try{ & $nodePath $npmCli ci; if($LASTEXITCODE -ne 0){throw 'Falha ao instalar dependências.'} }finally{Pop-Location}
}
Push-Location client
try{ & $nodePath node_modules\vite\bin\vite.js build; if($LASTEXITCODE -ne 0){throw 'Falha no build da interface.'} }finally{Pop-Location}
dotnet build server\Atendimento.Api.csproj
if($LASTEXITCODE -ne 0){throw 'Falha no build da API. Requer .NET SDK 8.0.400 ou superior da linha 8.'}
if($Action -eq 'Test'){
    $pythonCommand=Get-Command python -ErrorAction SilentlyContinue
    $pythonPath=if($pythonCommand){$pythonCommand.Source}else{Join-Path $env:USERPROFILE '.cache\codex-runtimes\codex-primary-runtime\dependencies\python\python.exe'}
    & $pythonPath tests\test_api.py
    if($LASTEXITCODE -ne 0){throw 'Testes falharam.'}
}elseif($Action -eq 'Run'){
    $env:ASPNETCORE_ENVIRONMENT='Development'
    Write-Host 'Abra http://127.0.0.1:5117 no navegador. Ctrl+C encerra o servidor.'
    dotnet run --no-build --project server\Atendimento.Api.csproj --no-launch-profile --urls http://127.0.0.1:5117
}
