<#
.SYNOPSIS
    Prueba completa de MiOptimizadorWin11.exe en un Windows 11 de usar y tirar.

.DESCRIPTION
    Recorre el menú, simula, aplica el perfil Seguro y lo revierte. Después de cada paso mira cómo ha quedado Windows desde fuera, con
    PowerShell, sin fiarse de lo que diga el programa.

    Cambia Windows de verdad, así que solo funciona dentro de una máquina virtual. Si es tuya, crea antes un punto de
    control en Hyper-V para poder volver atrás. Dentro de la máquina virtual, abre PowerShell como administrador y escribe:

        powershell -ExecutionPolicy Bypass -File .\ProbarEnWindows11.ps1 -Exe .\MiOptimizadorWin11.exe

    Código de salida: 0 si todo ha ido bien, 1 si algo ha fallado.
#>
param([Parameter(Mandatory)] [string] $Exe)

$ErrorActionPreference = 'Stop'
try {
    # Sin esto se pierden los acentos, y PowerShell cuela una marca invisible delante de la primera tecla que se envía.
    [Console]::OutputEncoding = [Console]::InputEncoding = New-Object Text.UTF8Encoding $false
}
catch { } # En una sesión remota no hay ventana.

$datos = Join-Path $env:ProgramData 'MiOptimizadorWin11'
$respaldo = Join-Path $datos 'backup_original.json'
$resumen = New-Object Collections.Generic.List[string]

# ---------- Frenos ----------

$yo = New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $yo.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Hace falta abrir PowerShell como administrador.'
}
$equipo = Get-CimInstance Win32_ComputerSystem
if ("$($equipo.Manufacturer) $($equipo.Model)" -notmatch 'Virtual|VMware|QEMU') {
    throw "Esto no es una máquina virtual, sino un equipo de verdad ($($equipo.Model)). Aquí no se hace la prueba."
}
if (Test-Path $respaldo) { throw "Esta máquina no está limpia: ya existe $respaldo. Revierte antes con --revertir." }
$Exe = (Resolve-Path -LiteralPath $Exe).ProviderPath

# ---------- Herramientas ----------

function Comprobar-Que([string] $Que, [bool] $Bien, [string] $Detalle) {
    $linea = $(if ($Bien) { '[BIEN] ' } else { '[MAL]  ' }) + $Que + $(if ($Detalle) { " ($Detalle)" })
    $resumen.Add($linea)
    Write-Host $linea -ForegroundColor $(if ($Bien) { 'Green' } else { 'Red' })
}

function Leer-Clave([hashtable] $Foto, [string] $Ruta, [switch] $Entera) {
    $clave = Get-Item -LiteralPath "Registry::$Ruta" -ErrorAction SilentlyContinue
    if (-not $clave) { return }
    $Foto["clave:$Ruta"] = 'existe'
    foreach ($nombre in $clave.GetValueNames()) {
        $dato = $clave.GetValue($nombre, $null, 'DoNotExpandEnvironmentNames')
        $Foto["registro:$Ruta|$nombre"] = "$($clave.GetValueKind($nombre)) $($dato -join ',')"
    }
    if ($Entera) { foreach ($hija in $clave.GetSubKeyNames()) { Leer-Clave $Foto "$Ruta\$hija" -Entera } }
}

# Todas las normas, todos los servicios, todas las tareas y las carpetas del Registro donde escribe el programa. También las
# de energía y juegos, que el perfil Seguro no debe tocar.
function Leer-Windows {
    $foto = @{}
    $actual = 'HKCU\Software\Microsoft\Windows\CurrentVersion'
    $control = 'HKLM\SYSTEM\CurrentControlSet\Control'
    'HKLM\SOFTWARE\Policies', 'HKCU\Software\Policies', 'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies',
    "$actual\StorageSense" | ForEach-Object { Leer-Clave $foto $_ -Entera }
    "$actual\ContentDeliveryManager", "$actual\Explorer\Advanced", "$actual\Explorer\Serialize", "$actual\SearchSettings",
    "$actual\BackgroundAccessApplications", "$actual\GameDVR", 'HKCU\System\GameConfigStore', 'HKCU\Software\Microsoft\GameBar',
    'HKCU\Software\Microsoft\DirectX\UserGpuPreferences', 'HKCU\Control Panel\Desktop', 'HKLM\SOFTWARE\Microsoft\Windows\Dwm',
    "$control\FileSystem", "$control\PriorityControl", "$control\Power\PowerThrottling", "$control\GraphicsDrivers" |
        ForEach-Object { Leer-Clave $foto $_ }

    foreach ($servicio in Get-ChildItem 'Registry::HKLM\SYSTEM\CurrentControlSet\Services' -ErrorAction SilentlyContinue) {
        $inicio = $servicio.GetValue('Start')
        if ($null -ne $inicio) {
            $foto["servicio:$($servicio.PSChildName)"] = "inicio $inicio, retrasado $([int] $servicio.GetValue('DelayedAutostart'))"
        }
    }
    foreach ($tarea in Get-ScheduledTask) {
        $foto["tarea:$($tarea.TaskPath)$($tarea.TaskName)"] = if ($tarea.Settings.Enabled) { 'habilitada' } else { 'deshabilitada' }
    }
    $foto['energia:plan'] = [string](powercfg.exe /getactivescheme)
    $foto
}

# Windows cambia algunos servicios por su cuenta, por ejemplo mientras se actualiza, y anota quién ha sido en el evento
# 7040. Lo que solo ha cambiado su propia cuenta (SYSTEM) no es cosa del programa.
function Leer-CambiosDeWindows {
    $eventos = @(Get-WinEvent -FilterHashtable @{ LogName = 'System'; Id = 7040; StartTime = $comienzo } -ErrorAction SilentlyContinue)
    $deOtros = @($eventos | Where-Object { $_.UserId.Value -ne 'S-1-5-18' } | ForEach-Object { "servicio:$($_.Properties[3].Value)" })
    $eventos | ForEach-Object { "servicio:$($_.Properties[3].Value)" } | Where-Object { $deOtros -notcontains $_ } | Sort-Object -Unique
}

function Comparar-Fotos([hashtable] $Antes, [hashtable] $Ahora) {
    $deWindows = @(Leer-CambiosDeWindows)
    @($Antes.Keys) + @($Ahora.Keys) | Sort-Object -Unique |
        Where-Object { $Antes[$_] -cne $Ahora[$_] -and $deWindows -notcontains $_ }
}

function Explicar-Diferencias([string[]] $Cuales, [hashtable] $Antes, [hashtable] $Ahora) {
    ($Cuales | ForEach-Object { "${_}: antes «$($Antes[$_])», ahora «$($Ahora[$_])»" }) -join '; '
}

function Leer-Puntos { Get-ComputerRestorePoint | Where-Object Description -eq 'Antes de MiOptimizadorWin11' }

# Sin opción se abre el menú, y las teclas son lo que escribiría una persona.
function Usar-Programa([string] $Opcion, [string[]] $Teclas) {
    Write-Host "`n########## MiOptimizadorWin11.exe $(if ($Opcion) { $Opcion } else { '(menú)' })" -ForegroundColor Cyan
    $lineas = if ($Opcion) { & $Exe $Opcion } else { $Teclas | & $Exe }
    $codigo = $LASTEXITCODE
    $lineas | Out-Host
    [pscustomobject]@{ Codigo = $codigo; Texto = $lineas -join "`n" }
}

function Abrir-App([string] $Direccion, [string] $Proceso) {
    Get-Process $Proceso -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    try { Start-Process $Direccion } catch { return "no se abre: $($_.Exception.Message.Trim())" }
    foreach ($intento in 1..30) {
        Start-Sleep -Seconds 1
        if (Get-Process $Proceso -ErrorAction SilentlyContinue) { break }
    }
    Start-Sleep -Seconds 3 # Si se cierra sola nada más abrirse, no cuenta.
    $abierta = Get-Process $Proceso -ErrorAction SilentlyContinue
    if (-not $abierta) { return 'no se abre' }
    $abierta | Stop-Process -Force -ErrorAction SilentlyContinue
    'funciona'
}

function Buscar-Actualizaciones {
    try {
        $resultado = (New-Object -ComObject Microsoft.Update.Session).CreateUpdateSearcher().Search('IsInstalled=0')
        if ($resultado.ResultCode -in 2, 3) { 'funciona' } else { "termina con el código $($resultado.ResultCode)" }
    }
    catch { "no funciona: $($_.Exception.Message.Trim())" }
}

function Probar-Windows {
    @{
        'Configuración'   = Abrir-App 'ms-settings:' 'SystemSettings'
        'Microsoft Store' = Abrir-App 'ms-windows-store:' 'WinStore.App'
        'Windows Update'  = Buscar-Actualizaciones
    }
}

function Comprobar-Windows([hashtable] $Antes, [string] $Cuando) {
    $ahora = Probar-Windows
    foreach ($que in $Antes.Keys | Sort-Object) {
        if ($Antes[$que] -eq 'funciona') { Comprobar-Que "$que funciona $Cuando" ($ahora[$que] -eq 'funciona') $ahora[$que] }
    }
}

# ---------- Cómo está la máquina antes de empezar ----------

# GitHub trae apagado lo que un Windows 11 normal trae encendido: así la prueba puede apagarlo y devolverlo.
if ($env:GITHUB_ACTIONS -eq 'true') {
    Set-Service DiagTrack -StartupType Automatic
    Start-Service DiagTrack
    '\Microsoft\Windows\Application Experience\', '\Microsoft\Windows\Customer Experience Improvement Program\',
    '\Microsoft\Windows\DiskDiagnostic\' | ForEach-Object { Get-ScheduledTask -TaskPath $_ } | Enable-ScheduledTask | Out-Null
}

$version = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$proteccion = Get-CimInstance Win32_SystemDriver -Filter "Name='UCPD'"
Write-Host "Windows: $($version.EditionID) $($version.DisplayVersion), compilación $($version.CurrentBuildNumber).$($version.UBR)"
Write-Host "Protección de ajustes de Windows (UCPD): $(if ($proteccion) { $proteccion.State } else { 'no existe' })"

$funcionaba = Probar-Windows
foreach ($que in $funcionaba.Keys | Sort-Object) {
    $aviso = if ($funcionaba[$que] -eq 'funciona') { '' } else { '. Ya era así antes de empezar, por eso no se puede probar aquí' }
    Write-Host "${que}: $($funcionaba[$que])$aviso"
}
$diagTrack = (Get-Service DiagTrack).Status
$puntosAntes = @(Leer-Puntos).Count
$comienzo = Get-Date
$antes = Leer-Windows
Write-Host "Servicio de telemetría (DiagTrack): $diagTrack. Cosas apuntadas para comparar: $($antes.Count)"

# ---------- 1. El menú, con la simulación encendida ----------

# S enciende la simulación. Después, cada opción con su Intro para continuar. Al quedarse sin teclas, el programa contesta
# que no a lo que pregunte y se cierra.
$menu = Usar-Programa -Teclas 'S', 'M1', '', 'V', '', 'P', '0', '', 'R', '', '2'
$diferencias = @(Comparar-Fotos $antes (Leer-Windows))
$partes = 'SE ABREN SOLAS AL ENCENDER', 'Seguridad del dispositivo', 'Solo OverlayTestMode = 5', 'No hay nada que revertir',
    'PERFIL GAMING', 'pero no se ha escrito nada'
$faltan = @($partes | Where-Object { $menu.Texto -notmatch $_ })
Comprobar-Que 'El menú funciona de principio a fin' ($menu.Codigo -eq 0 -and $faltan.Count -eq 0) (
    "código $($menu.Codigo)" + $(if ($faltan) { '; no aparece: ' + ($faltan -join ', ') }))
Comprobar-Que 'El menú no cambia nada con la simulación encendida' ($diferencias.Count -eq 0) ($diferencias -join '; ')

# ---------- 2. Simular ----------

$simular = Usar-Programa '--simular'
$diferencias = @(Comparar-Fotos $antes (Leer-Windows))
Comprobar-Que '--simular termina bien' ($simular.Codigo -eq 0) "código $($simular.Codigo)"
Comprobar-Que '--simular no cambia nada' ($diferencias.Count -eq 0) ($diferencias -join '; ')
Comprobar-Que '--simular no crea ni respaldo ni punto de restauración' (
    -not (Test-Path $respaldo) -and @(Leer-Puntos).Count -eq $puntosAntes)

# ---------- 3. Aplicar el perfil Seguro ----------

$inicio = Get-Date
$aplicar = Usar-Programa '--aplicar-seguro'
$aplicado = Leer-Windows
$cambiado = @(Comparar-Fotos $antes $aplicado)
Comprobar-Que '--aplicar-seguro llega hasta el final' ($aplicar.Codigo -in 0, 3) "código $($aplicar.Codigo)"

$copias = @(Get-CimInstance Win32_ShadowCopy | Where-Object InstallDate -ge $inicio.AddSeconds(-5))
Comprobar-Que 'Hay un punto de restauración nuevo, con su copia del disco' (
    @(Leer-Puntos).Count -eq $puntosAntes + 1 -and $copias.Count -gt 0) "puntos: $(@(Leer-Puntos).Count), copias: $($copias.Count)"

$hayRespaldo = Test-Path $respaldo
Comprobar-Que 'El respaldo está en ProgramData' $hayRespaldo $respaldo
$guardado = if ($hayRespaldo) { @((Get-Content $respaldo -Raw -Encoding UTF8 | ConvertFrom-Json).Entradas) } else { @() }
$sinGuardar = @($cambiado | Where-Object { $_ -notlike 'clave:*' -and $guardado.Id -notcontains $_ })
$cuantos = 'registro', 'servicio', 'tarea' | ForEach-Object { @($cambiado -like "${_}:*").Count }
Comprobar-Que 'Cambia de verdad el Registro, los servicios y las tareas' ($cuantos -notcontains 0) (
    "valores del Registro: $($cuantos[0]), servicios: $($cuantos[1]), tareas: $($cuantos[2])")
Comprobar-Que 'Todo lo que ha cambiado estaba antes en el respaldo' ($sinGuardar.Count -eq 0) (
    Explicar-Diferencias $sinGuardar $antes $aplicado)
Comprobar-Que 'El servicio de telemetría está parado y deshabilitado' (
    (Get-Service DiagTrack).Status -eq 'Stopped' -and $aplicado['servicio:DiagTrack'] -like 'inicio 4,*')

# Lo que sigue igual aunque el programa haya intentado cambiarlo: Windows lo protege, y el programa debe decirlo.
$protegido = @($guardado | Where-Object { $cambiado -notcontains $_.Id })
$sinAvisar = @($protegido | Where-Object { $aplicar.Texto -notmatch "\[X\].*$([regex]::Escape(($_.Id -split '\|')[-1])): Windows protege" })
Comprobar-Que 'Avisa de lo que Windows no deja cambiar y sigue con lo demás' (
    $sinAvisar.Count -eq 0 -and ($aplicar.Codigo -eq 3) -eq ($protegido.Count -gt 0)) (
    "protegido: $(if ($protegido) { @($protegido | ForEach-Object { ($_.Id -split '\|')[-1] }) -join ', ' } else { 'nada' })")
if ($proteccion.State -eq 'Running') {
    Comprobar-Que 'Explica que Windows protege los Widgets, sin intentarlo' (
        $aplicar.Texto -match 'Desactivar los Widgets: Windows no deja' -and $aplicar.Texto -notmatch 'AllowNewsAndInterests')
}
Comprobar-Windows $funcionaba 'con el perfil aplicado'

# ---------- 4. Revertir ----------

$revertir = Usar-Programa '--revertir'
Comprobar-Que '--revertir termina bien' ($revertir.Codigo -eq 0) "código $($revertir.Codigo)"
foreach ($intento in 1..30) {
    if ((Get-Service DiagTrack).Status -eq $diagTrack) { break }
    Start-Sleep -Seconds 1 # Windows tarda un momento en arrancar un servicio.
}
$final = Leer-Windows
$diferencias = @(Comparar-Fotos $antes $final)
Comprobar-Que 'Registro, servicios, tareas y energía están igual que al principio' ($diferencias.Count -eq 0) (
    "comparado: $($antes.Count)" + $(if ($diferencias) { '; distinto: ' + (Explicar-Diferencias $diferencias $antes $final) }))
Comprobar-Que 'El servicio de telemetría ha vuelto a como estaba' ((Get-Service DiagTrack).Status -eq $diagTrack) "$diagTrack"
Comprobar-Que 'El respaldo usado queda archivado' (-not (Test-Path $respaldo) -and (Test-Path "$datos\backup_revertido_*.json"))
Comprobar-Windows $funcionaba 'después de revertir'

# ---------- Resultado ----------

$fallos = @($resumen -like '`[MAL]*').Count
Write-Host "`n########## RESUMEN" -ForegroundColor Cyan
$resumen | ForEach-Object { Write-Host $_ }
$deWindows = @(Leer-CambiosDeWindows) -replace '^servicio:'
if ($deWindows) { Write-Host "Servicios que ha cambiado Windows por su cuenta mientras tanto: $($deWindows -join ', ')" }
Write-Host $(if ($fallos) { "`nHAN FALLADO $fallos DE $($resumen.Count) COMPROBACIONES" } else { "`nTODO BIEN: $($resumen.Count) comprobaciones" })
exit ([int]($fallos -gt 0))
