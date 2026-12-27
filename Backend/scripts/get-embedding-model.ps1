$ErrorActionPreference = 'Stop'

$revision = '1110a243fdf4706b3f48f1d95db1a4f5529b4d41'
$files = @{
    'onnx/model.onnx' = '6fd5d72fe4589f189f8ebc006442dbb529bb7ce38f8082112682524616046452'
    'tokenizer.json' = 'be50c3628f2bf5bb5e3a7f17b1f74611b2561a3a27eeab05e5aa30f411572037'
}
$target = Join-Path $PSScriptRoot '..\models\all-MiniLM-L6-v2'
New-Item -ItemType Directory -Force -Path $target | Out-Null

foreach ($relativePath in $files.Keys) {
    $fileName = Split-Path $relativePath -Leaf
    $destination = Join-Path $target $fileName
    $temporary = "$destination.download"
    $uri = "https://huggingface.co/sentence-transformers/all-MiniLM-L6-v2/resolve/$revision/$relativePath"
    try {
        Invoke-WebRequest -Uri $uri -OutFile $temporary
        $actual = (Get-FileHash -LiteralPath $temporary -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -ne $files[$relativePath]) { throw "SHA-256 verification failed for $fileName." }
        Move-Item -LiteralPath $temporary -Destination $destination -Force
        Write-Host "Verified and installed $fileName."
    }
    finally {
        Remove-Item -LiteralPath $temporary -Force -ErrorAction SilentlyContinue
    }
}
