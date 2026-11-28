param([string]$ModelCache)
# Build the Windows Host's offline sentence encoder. Run from any directory.
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$dest=Join-Path $root 'Assets/StreamingAssets/DealerLanguage'
if (!$ModelCache) { $ModelCache=Join-Path $root '.ai/DealerLanguageDownload' }
[IO.Directory]::CreateDirectory($dest) | Out-Null
[IO.Directory]::CreateDirectory($ModelCache) | Out-Null
$revision='614241f622f53c4eeff9890bdc4f31cfecc418b3'
$base="https://huggingface.co/intfloat/multilingual-e5-small/resolve/$revision/"
$files=@(
    @('onnx/model_qint8_avx512_vnni.onnx','model.onnx','DD476DD0C2514E9B9BE83AEB3853FAC0763E0BDF4A71645407587D77C48A2D88'),
    @('sentencepiece.bpe.model','sentencepiece.bpe.model','CFC8146ABE2A0488E9E2A0C56DE7952F7C11AB059ECA145A0A727AFCE0DB2865')
)
foreach($f in $files) {
    $cached=Join-Path $ModelCache $f[1]
    if (!(Test-Path -LiteralPath $cached)) {
        Invoke-WebRequest -Uri ($base+$f[0]) -OutFile "$cached.part"
        if ((Get-FileHash -LiteralPath "$cached.part").Hash -ne $f[2]) { throw "Download hash mismatch for $($f[1])" }
        Move-Item -LiteralPath "$cached.part" -Destination $cached
    }
    if ((Get-FileHash -LiteralPath $cached).Hash -ne $f[2]) { throw "Model cache hash mismatch for $($f[1])" }
    Copy-Item -LiteralPath $cached -Destination (Join-Path $dest $f[1])
}
$publish=Join-Path $root '.ai/DealerLanguagePublish'
dotnet publish (Join-Path $PSScriptRoot 'DealerLanguageHost/DealerLanguage.csproj') -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:DebugType=None --nologo -o $publish
if ($LASTEXITCODE) { throw 'DealerLanguage publish failed.' }
foreach($name in 'DealerLanguage.exe','onnxruntime.dll','onnxruntime_providers_shared.dll') {
    Copy-Item -LiteralPath (Join-Path $publish $name) -Destination $dest
}
if (!(Test-Path (Join-Path $dest 'calibration.bin'))) { throw 'Missing versioned calibration.bin.' }
