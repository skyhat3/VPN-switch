$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    if ((Get-Item -LiteralPath '.\VPN-switch.exe').VersionInfo.FileVersion -ne '2.1.2.0') {throw 'Run build.ps1 for v2.1.2 before packaging.'}
    $template=Get-Content -LiteralPath '.\docs\guide.template.html' -Encoding UTF8 -Raw
    $html=$template
    $pics=@{SIX='six';URL='add-url';LOCAL='add-local';DASH='synthetic';USAGE='usage'}
    foreach($tag in $pics.Keys){
        $png=Join-Path $PSScriptRoot ('checks\run\'+$pics[$tag]+'.png')
        $html=$html.Replace('@@'+$tag+'@@',[Convert]::ToBase64String([IO.File]::ReadAllBytes($png)))
    }
    if($html.Contains('@@')){throw 'Not all guide pictures were inserted.'}
    Copy-Item -LiteralPath '.\lib\YamlDotNet.LICENSE.txt' -Destination '.\YamlDotNet.LICENSE.txt' -Force
    [IO.File]::WriteAllText("$PSScriptRoot\快速上手.html",$html,[Text.UTF8Encoding]::new($false))
    $release='VPN-switch-2.1.2-win-x64.zip'
    $code='VPN-switch-2.1.2-source.zip'
    $files=@('VPN-switch.exe','YamlDotNet.LICENSE.txt','快速上手.html','恢复系统代理.cmd','README.md','使用说明.txt','验证记录.md')
    Compress-Archive -LiteralPath $files -DestinationPath $release -CompressionLevel Optimal -Force
    Compress-Archive -LiteralPath @('src','tests','docs','lib','README.md','使用说明.txt','build.ps1','package.ps1','恢复系统代理.cmd','验证记录.md') -DestinationPath $code -CompressionLevel Optimal -Force
    $lines=foreach($file in ($files+@($release,$code))) { (Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash + '  ' + $file }
    $lines|Set-Content -Encoding utf8 -LiteralPath '.\SHA256SUMS.txt'
    Get-Content -Encoding utf8 -LiteralPath '.\SHA256SUMS.txt'
} finally { Pop-Location }
