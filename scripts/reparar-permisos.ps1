#requires -RunAsAdministrator
# Repara permisos de la base de la central en Windows.
# No modifica ni copia la base: solo quita el atributo de solo lectura y da permiso
# de escritura a la carpeta de datos. Ejecutar con la central cerrada.

$ErrorActionPreference = 'Stop'

$data = Join-Path $env:ProgramData 'CyberCafe'
if (-not (Test-Path -LiteralPath $data)) {
    New-Item -ItemType Directory -Path $data -Force | Out-Null
}

Write-Host "Reparando permisos de: $data"

# Solo archivos de SQLite. No se tocan audios, imagenes ni reportes.
$dbFiles = @(
    'cybercafe.db',
    'cybercafe.db-journal',
    'cybercafe.db-wal',
    'cybercafe.db-shm'
) | ForEach-Object { Join-Path $data $_ }

foreach ($file in $dbFiles) {
    if (Test-Path -LiteralPath $file) {
        attrib -R $file
    }
}

# S-1-5-32-545 = grupo Users (funciona en cualquier idioma de Windows).
& icacls $data /grant '*S-1-5-32-545:(OI)(CI)M' /T /C | Out-Null
if ($LASTEXITCODE -ne 0) {
    throw "icacls termino con codigo $LASTEXITCODE"
}

# Prueba real de que se puede crear el journal de SQLite en esa carpeta.
$probe = Join-Path $data ('.write-test-' + [guid]::NewGuid().ToString('N'))
try {
    [IO.File]::WriteAllText($probe, 'ok')
    Write-Host 'Escritura verificada.'
}
finally {
    if (Test-Path -LiteralPath $probe) {
        Remove-Item -LiteralPath $probe -Force
    }
}

Write-Host 'Listo. Abre la central y vuelve a intentar cerrar el turno. No se borraron datos.'
