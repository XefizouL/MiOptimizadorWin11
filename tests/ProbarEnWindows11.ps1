<#
.SYNOPSIS
    Prueba completa de MiOptimizadorWin11-CLI.exe (la consola), y con -Gui también de MiOptimizadorWin11.exe (la ventana),
    en un Windows 11 de usar y tirar.

.DESCRIPTION
    Recorre el menú, simula, pasa la auditoría de seguridad (que solo mira), le quita un momento lo que necesita el punto de
    restauración (el servicio swprv y la Protección del sistema) para ver qué dice, y aplica y revierte el perfil Seguro. Después
    prueba lo que no está en los perfiles: las apps de inicio, SysMain y Prefetch, la revisión, deshacer un solo ajuste, la
    medición, la Tienda, la limpieza profunda y los dos valores de Multimedia (O3 y O4). Al final aplica y revierte el perfil
    Gaming contestando que sí a todo, también a quitar apps y a borrar temporales. Tras cada paso mira cómo ha quedado
    Windows desde fuera, con PowerShell, sin fiarse de lo que diga el programa, y comprueba que lo importante sigue
    funcionando.

    Cambia Windows de verdad, así que solo funciona dentro de una máquina virtual. Si es tuya, crea antes un punto de
    control en Hyper-V para poder volver atrás. Dentro de la máquina virtual, abre PowerShell como administrador y escribe:

        powershell -ExecutionPolicy Bypass -File .\ProbarEnWindows11.ps1 -Exe .\MiOptimizadorWin11-CLI.exe -Reiniciar

    Con -Reiniciar, la máquina se reinicia con el perfil Gaming puesto, porque muchos ajustes no hacen efecto hasta entonces.
    Inicia sesión otra vez y la prueba sigue sola. No uses la máquina mientras dura: abre y cierra ventanas.

    Con -Gui .\MiOptimizadorWin11.exe, al principio abre también la ventana en su modo de prueba (--autoprueba): recorre
    sola sus páginas, guarda una captura de cada una en la carpeta capturas, junto a este archivo, y se cierra. No debe
    cambiar nada.

    Todo queda escrito en resultado.log, junto a este archivo. Código de salida: 0 si todo ha ido bien, 1 si algo ha fallado.
    Son hasta 82 comprobaciones, 84 con -Gui; con -Reiniciar, hasta 85 y 87. Algunas dependen del equipo (la protección
    UCPD, la seguridad de Windows entre las apps de inicio, la Tienda, una actualización esperando a reiniciar...).
#>
param(
    [Parameter(Mandatory)] [string] $Exe, # La consola: MiOptimizadorWin11-CLI.exe
    [string] $Gui, # La ventana: MiOptimizadorWin11.exe. Si se pone, también se prueba su modo de prueba (--autoprueba).
    [switch] $Reiniciar,
    [switch] $Seguir # Lo pone la propia prueba para continuar después del reinicio.
)

$ErrorActionPreference = 'Stop'
try {
    # Sin esto se pierden los acentos, y PowerShell cuela una marca invisible delante de la primera tecla que se envía.
    [Console]::OutputEncoding = [Console]::InputEncoding = New-Object Text.UTF8Encoding $false
}
catch { } # En una sesión remota no hay ventana.

$datos = Join-Path $env:ProgramData 'MiOptimizadorWin11'
$respaldo = Join-Path $datos 'backup_original.json'
$aMedias = Join-Path $PSScriptRoot 'prueba-a-medias.xml'
$capturas = Join-Path $PSScriptRoot 'capturas' # Donde deja la ventana sus capturas y su informe.
$multimedia = 'HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' # MMCSS: O3 y O4.
$tareaParaSeguir = 'MiOptimizadorWin11 - seguir la prueba'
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
if (-not $Seguir -and (Test-Path $respaldo)) {
    throw "Esta máquina no está limpia: ya existe $respaldo. Revierte antes con --revertir."
}
$Exe = (Resolve-Path -LiteralPath $Exe).ProviderPath
if ($Gui) { $Gui = (Resolve-Path -LiteralPath $Gui).ProviderPath }

# ---------- Cómo está Windows ----------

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

# Todas las normas, todos los servicios, todas las tareas y las carpetas del Registro donde escribe el programa.
function Leer-Windows {
    $foto = @{}
    $actual = 'HKCU\Software\Microsoft\Windows\CurrentVersion'
    $control = 'HKLM\SYSTEM\CurrentControlSet\Control'
    $deTodos = 'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion'
    'HKLM\SOFTWARE\Policies', 'HKCU\Software\Policies', 'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies',
    "$actual\StorageSense", "$actual\Explorer\StartupApproved", "$deTodos\Explorer\StartupApproved" |
        ForEach-Object { Leer-Clave $foto $_ -Entera }
    "$actual\ContentDeliveryManager", "$actual\Explorer\Advanced", "$actual\Explorer\Serialize", "$actual\SearchSettings",
    "$actual\BackgroundAccessApplications", "$actual\GameDVR", 'HKCU\System\GameConfigStore', 'HKCU\Software\Microsoft\GameBar',
    'HKCU\Software\Microsoft\DirectX\UserGpuPreferences', 'HKCU\Control Panel\Desktop', 'HKLM\SOFTWARE\Microsoft\Windows\Dwm',
    "$actual\Run", "$deTodos\Run", 'HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run',
    "$control\Session Manager\Memory Management\PrefetchParameters", $multimedia,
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
    powercfg.exe /list | Select-String '[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}' |
        ForEach-Object { $foto["plan:$($_.Matches[0].Value)"] = 'existe' }
    $foto['memoria:compresion'] = "$((Get-MMAgent -ErrorAction SilentlyContinue).MemoryCompression)"
    $foto
}

# Para la auditoría, además de lo de siempre, lo que ella lee: sus claves del Registro, las suscripciones de WMI y los
# archivos de etc (hosts). Quedan fuera las claves que Windows cambia solo (Defender al actualizarse, Terminal Server al
# conectarse) y Winlogon, que guarda datos de la cuenta. De la carpeta del programa cuenta todo menos su registro de
# actividad, en el que anota siempre que se ha abierto.
function Leer-LoQueMiraLaAuditoria {
    $foto = Leer-Windows
    $control = 'HKLM\SYSTEM\CurrentControlSet\Control'
    $servicios = 'HKLM\SYSTEM\CurrentControlSet\Services'
    $nt = 'HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    $cortafuegos = "$servicios\SharedAccess\Parameters\FirewallPolicy"
    'HKLM\SOFTWARE\Microsoft\Windows Defender\Exclusions', 'HKLM\SOFTWARE\Microsoft\Windows Defender\Windows Defender Exploit Guard',
    "$nt\Image File Execution Options", 'HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows NT\CurrentVersion\Image File Execution Options',
    "$nt\SilentProcessExit", "$control\SecurityProviders\SCHANNEL", "$control\DeviceGuard", "$servicios\NetBT\Parameters" |
        ForEach-Object { Leer-Clave $foto $_ -Entera }
    "$control\Lsa", "$control\CI\Config", "$control\CI\Policy", "$control\SecureBoot\State", "$servicios\LanmanServer\Parameters",
    "$servicios\LanmanWorkstation\Parameters", "$servicios\Dnscache\Parameters", "$cortafuegos\DomainProfile",
    "$cortafuegos\StandardProfile", "$cortafuegos\PublicProfile" |
        ForEach-Object { Leer-Clave $foto $_ }

    foreach ($clase in '__EventFilter', '__EventConsumer', '__FilterToConsumerBinding') {
        foreach ($objeto in @(Get-CimInstance -Namespace root\subscription -ClassName $clase -ErrorAction SilentlyContinue)) {
            $nombre = if ($clase -eq '__FilterToConsumerBinding') { "$($objeto.Filter.Name) -> $($objeto.Consumer.Name)" } else { $objeto.Name }
            $foto["wmi:$($objeto.CimClass.CimClassName)|$nombre"] = 'existe'
        }
    }

    $propios = (Join-Path $datos 'optimizador_log.txt'), (Join-Path $datos 'optimizador_log.anterior.txt')
    $carpetas = (Join-Path $env:windir 'System32\drivers\etc'), $datos
    foreach ($archivo in @(Get-ChildItem -LiteralPath $carpetas -File -Recurse -Force -ErrorAction SilentlyContinue)) {
        if ($propios -contains $archivo.FullName) { continue }
        $huella = (Get-FileHash -LiteralPath $archivo.FullName -Algorithm SHA256 -ErrorAction SilentlyContinue).Hash
        $foto["archivo:$($archivo.FullName)"] = "$($archivo.Length) bytes, escrito $($archivo.LastWriteTimeUtc.ToString('o')), SHA-256 $huella"
    }
    $foto
}

# Windows cambia algunos servicios por su cuenta, por ejemplo mientras se actualiza, y anota quién ha sido en el evento
# 7040. Lo que solo han cambiado sus cuentas de servicio (SYSTEM, LOCAL SERVICE y NETWORK SERVICE) no es cosa del programa,
# que trabaja con la cuenta de la persona.
function Leer-CambiosDeWindows {
    $eventos = @(Get-WinEvent -FilterHashtable @{ LogName = 'System'; Id = 7040; StartTime = $comienzo } -ErrorAction SilentlyContinue)
    $deOtros = @($eventos | Where-Object { $_.UserId.Value -notin 'S-1-5-18', 'S-1-5-19', 'S-1-5-20' } | ForEach-Object { "servicio:$($_.Properties[3].Value)" })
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

function Leer-Apps {
    @(Get-AppxPackage -PackageTypeFilter Main | Where-Object { -not $_.NonRemovable }).Name +
        @(Get-AppxProvisionedPackage -Online).DisplayName | Sort-Object -Unique
}

# ---------- Que Windows siga funcionando ----------

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$enPantalla = [Windows.Automation.AutomationElement]

# Espera a que se cierre del todo: si una app se abre mientras se está cerrando, Windows la deja colgada.
function Cerrar-App([string] $Proceso) {
    $abierta = Get-Process $Proceso -ErrorAction SilentlyContinue
    if (-not $abierta) { return }
    $abierta | Stop-Process -Force -ErrorAction SilentlyContinue
    $abierta | Wait-Process -Timeout 20 -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 2
}

function Abrir-Configuracion([string] $Pagina) {
    Cerrar-App SystemSettings
    Start-Process "ms-settings:$Pagina"
}

# Espera a que aparezca en una app algo con uno de esos nombres internos, que son iguales en todos los idiomas.
function Esperar-EnPantalla([string[]] $Nombres) {
    $deUnaApp = New-Object Windows.Automation.PropertyCondition ($enPantalla::ClassNameProperty), 'ApplicationFrameWindow'
    foreach ($intento in 1..60) {
        Start-Sleep -Milliseconds 500
        try {
            foreach ($ventana in $enPantalla::RootElement.FindAll('Children', $deUnaApp)) {
                foreach ($nombre in $Nombres) {
                    $buscado = New-Object Windows.Automation.PropertyCondition ($enPantalla::AutomationIdProperty), $nombre
                    $encontrados = @($ventana.FindAll('Descendants', $buscado))
                    if ($encontrados.Count) { return $encontrados }
                }
            }
        }
        catch { } # La ventana ha cambiado mientras se miraba: se vuelve a mirar.
    }
}

function Probar-AppsInstaladas {
    Abrir-Configuracion 'appsfeatures'
    if (@(Esperar-EnPantalla 'AppOptionsButton').Count) { 'funciona' } else { 'no sale ninguna app en la lista' }
}

# La enciende con su botón, espera a que Windows la dé por encendida y la deja como estaba.
function Probar-LuzNocturna {
    Abrir-Configuracion 'nightlight'
    $encender, $apagar = 'On', 'Off' | ForEach-Object { "SystemSettings_Display_BlueLight_ManualToggle${_}_Button" }
    $boton = @(Esperar-EnPantalla $encender, $apagar)[0]
    if (-not $boton) { return 'no sale el botón' }
    if (-not $boton.Current.IsEnabled) { return 'Windows no la ofrece con esta pantalla' }
    $alEmpezar = $boton.Current.AutomationId
    foreach ($siguiente in ($encender, $apagar -ne $alEmpezar)[0], $alEmpezar) {
        $boton.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        $boton = @(Esperar-EnPantalla $siguiente)[0]
        if (-not $boton) { return 'el botón no hace nada' }
    }
    'funciona'
}

function Probar-Tienda {
    Cerrar-App WinStore.App
    Start-Process 'ms-windows-store:'
    foreach ($intento in 1..30) {
        Start-Sleep -Seconds 1
        if (Get-Process WinStore.App -ErrorAction SilentlyContinue) { break }
    }
    Start-Sleep -Seconds 3 # Si se cierra sola nada más abrirse, no cuenta.
    if (-not (Get-Process WinStore.App -ErrorAction SilentlyContinue)) { return 'no se abre' }
    Cerrar-App WinStore.App
    'funciona'
}

function Probar-Actualizaciones {
    $resultado = (New-Object -ComObject Microsoft.Update.Session).CreateUpdateSearcher().Search('IsInstalled=0')
    if ($resultado.ResultCode -in 2, 3) { 'funciona' } else { "termina con el código $($resultado.ResultCode)" }
}

function Probar-Windows {
    $pruebas = [ordered]@{
        'Configuración > Aplicaciones instaladas' = { Probar-AppsInstaladas }
        'Microsoft Store'                         = { Probar-Tienda }
        'Windows Update'                          = { Probar-Actualizaciones }
        'Luz nocturna'                            = { Probar-LuzNocturna }
    }
    $resultado = [ordered]@{}
    foreach ($que in $pruebas.Keys) {
        $resultado[$que] = try { & $pruebas[$que] } catch { "da error: $($_.Exception.Message.Trim())" }
    }
    Cerrar-App SystemSettings
    $resultado
}

function Comprobar-Windows([string] $Cuando) {
    $ahora = Probar-Windows
    foreach ($que in $ahora.Keys) {
        if ($funcionaba[$que] -ne 'funciona') { continue }
        Comprobar-Que "$que funciona $Cuando" ($ahora[$que] -eq 'funciona') ($ahora[$que] -replace '^funciona$')
    }
}

# ---------- Usar el programa ----------

# Sin opción se abre el menú, y las teclas son lo que escribiría una persona. La opción puede ir en varias partes, como
# '--auditar', '--guardar', 'informe.md': cada una le llega al programa por separado.
function Usar-Programa([string[]] $Opcion, [string[]] $Teclas) {
    Write-Host "`n########## MiOptimizadorWin11-CLI.exe $(if ($Opcion) { $Opcion -join ' ' } else { '(menú)' })" -ForegroundColor Cyan
    $lineas = if ($Opcion) { $Teclas | & $Exe $Opcion } else { $Teclas | & $Exe }
    $codigo = $LASTEXITCODE
    $lineas | Out-Host
    [pscustomobject]@{ Codigo = $codigo; Texto = $lineas -join "`n" }
}

# La ventana no usa la consola: si se abriera con &, PowerShell no esperaría a que se cierre. Se abre con Start-Process y se
# espera a que acabe sola, como mucho 9 minutos; si no, se cierra a la fuerza y cuenta como fallo. Sus capturas y su
# informe quedan en la carpeta capturas, junto a este archivo.
function Usar-Ventana {
    Write-Host "`n########## $(Split-Path $Gui -Leaf) --autoprueba $capturas" -ForegroundColor Cyan
    # Que no cuenten las capturas de una prueba anterior.
    if (Test-Path -LiteralPath $capturas) { Remove-Item -LiteralPath $capturas -Recurse -Force }
    New-Item -ItemType Directory -Force $capturas | Out-Null
    try {
        $proceso = Start-Process -FilePath $Gui -ArgumentList "--autoprueba `"$capturas`"" -PassThru
    }
    catch {
        return [pscustomobject]@{ Codigo = "no se ha podido abrir: $($_.Exception.Message)"; Capturas = 0 }
    }
    $null = $proceso.Handle # Sin esto, al acabar no siempre se puede leer el código de salida.
    $cerrada = $proceso.WaitForExit(540000) # 9 minutos
    if (-not $cerrada) {
        Stop-Process -Id $proceso.Id -Force -ErrorAction SilentlyContinue
        $proceso.WaitForExit(20000) | Out-Null
    }
    $informe = Join-Path $capturas 'informe-autoprueba.txt'
    if (Test-Path -LiteralPath $informe) { Get-Content -LiteralPath $informe -Encoding UTF8 | Out-Host }
    else { Write-Host "La ventana no ha dejado su informe: $informe" }
    $codigo = if ($cerrada) { $proceso.ExitCode } else { 'no se ha cerrado sola en 9 minutos' }
    $fotos = @(Get-ChildItem -LiteralPath $capturas -Filter *.png -ErrorAction SilentlyContinue | Where-Object Length -gt 0).Count
    [pscustomobject]@{ Codigo = $codigo; Capturas = $fotos }
}

# Devuelve lo que hace falta para revertirlo después, también si hay un reinicio por medio.
function Aplicar-Perfil([string] $Perfil, [string] $Opcion, [string[]] $Teclas) {
    $antes = Leer-Windows
    $telemetria = "$((Get-Service DiagTrack).Status)"
    $puntosAntes = @(Leer-Puntos).SequenceNumber
    $inicio = Get-Date

    $salida = Usar-Programa $Opcion $Teclas
    $aplicado = Leer-Windows
    $cambiado = @(Comparar-Fotos $antes $aplicado)
    Comprobar-Que "${Perfil}: llega hasta el final" ($salida.Texto -match 'Terminado\. Cambios aplicados y comprobados: \d+' -and
        $salida.Codigo -in 0, 3) "código $($salida.Codigo)"

    $puntos = @(Leer-Puntos | Where-Object { $puntosAntes -notcontains $_.SequenceNumber })
    $copias = @(Get-CimInstance Win32_ShadowCopy | Where-Object InstallDate -ge $inicio.AddSeconds(-5))
    Comprobar-Que "${Perfil}: hay un punto de restauración nuevo, con su copia del disco" ($puntos.Count -eq 1 -and $copias.Count -gt 0) (
        "puntos: $($puntos.Count), copias: $($copias.Count)")

    $hayRespaldo = Test-Path $respaldo
    Comprobar-Que "${Perfil}: el respaldo está en ProgramData" $hayRespaldo $respaldo
    $guardado = if ($hayRespaldo) { @((Get-Content $respaldo -Raw -Encoding UTF8 | ConvertFrom-Json).Entradas.Id) } else { @() }

    $cuantos = 'registro', 'servicio', 'tarea' | ForEach-Object { @($cambiado -like "${_}:*").Count }
    Comprobar-Que "${Perfil}: cambia de verdad el Registro, los servicios y las tareas" ($cuantos -notcontains 0) (
        "valores del Registro: $($cuantos[0]), servicios: $($cuantos[1]), tareas: $($cuantos[2])")
    # Las carpetas del Registro y los planes de energía que crea no existían: no hay nada que guardar, pero deben irse al revertir.
    $sinGuardar = @($cambiado | Where-Object { $_ -notmatch '^(clave|plan):' -and $guardado -notcontains $_ })
    Comprobar-Que "${Perfil}: todo lo que ha cambiado estaba antes en el respaldo" ($sinGuardar.Count -eq 0) (
        Explicar-Diferencias $sinGuardar $antes $aplicado)
    Comprobar-Que "${Perfil}: el servicio de telemetría está parado y deshabilitado" (
        (Get-Service DiagTrack).Status -eq 'Stopped' -and $aplicado['servicio:DiagTrack'] -like 'inicio 4,*')

    # Lo que sigue igual aunque el programa haya intentado cambiarlo: Windows lo protege, y el programa debe decirlo.
    $protegido = @($guardado | Where-Object { $cambiado -notcontains $_ } | ForEach-Object { ($_ -split '\|')[-1] })
    $sinAvisar = @($protegido | Where-Object { $salida.Texto -notmatch "\[X\].*$([regex]::Escape($_)): Windows protege" })
    $otrosFallos = @($salida.Texto -split "`n" | Where-Object { $_ -match '^\s*\[X\]' -and $_ -notmatch 'Windows protege' })
    Comprobar-Que "${Perfil}: avisa de lo que Windows no deja cambiar, y lo demás lo hace" ($sinAvisar.Count + $otrosFallos.Count -eq 0) (
        "protegido: $(if ($protegido) { $protegido -join ', ' } else { 'nada' })" + $(if ($otrosFallos) { '; fallos: ' + ($otrosFallos -join ' / ') }))
    if ((Get-CimInstance Win32_SystemDriver -Filter "Name='UCPD'").State -eq 'Running') {
        Comprobar-Que "${Perfil}: explica que Windows protege los Widgets, sin intentarlo" (
            $salida.Texto -match 'Desactivar los Widgets: Windows no deja' -and $salida.Texto -notmatch 'AllowNewsAndInterests')
    }
    @{ Perfil = $Perfil; Antes = $antes; Aplicado = $aplicado; Guardado = $guardado; Telemetria = $telemetria }
}

# Desde la 2.0.0, el Sensor de almacenamiento se respeta: si ya estaba encendido, no se toca nada suyo (tampoco cada cuánto
# se pone en marcha); si estaba apagado, puede encenderse para los temporales, pero cada cuánto (2048) solo se pone si no
# había nada elegido. No va dentro de Aplicar-Perfil porque las versiones 1.x sí lo cambiaban, y la prueba de los
# respaldos viejos aplica los perfiles con ellas.
function Comprobar-Sensor([hashtable] $Ronda) {
    $antes, $aplicado = $Ronda.Antes, $Ronda.Aplicado
    $politica = 'registro:HKCU\Software\Microsoft\Windows\CurrentVersion\StorageSense\Parameters\StoragePolicy'
    $encendido = $antes["$politica|01"] -eq 'DWord 1'
    $delSensor = @(Comparar-Fotos $antes $aplicado | Where-Object { $_ -match '^(registro|clave):.*StorageSense' })
    # Si estaba apagado, solo cuenta que cambie una frecuencia que ya había.
    if (-not $encendido) { $delSensor = @($delSensor -eq "$politica|2048" | Where-Object { $antes.ContainsKey($_) }) }
    Comprobar-Que "$($Ronda.Perfil): respeta lo que ya tenía puesto el Sensor de almacenamiento" ($delSensor.Count -eq 0) (
        "estaba $(if ($encendido) { 'encendido' } else { 'apagado' })" +
        $(if ($delSensor) { ': ' + (Explicar-Diferencias $delSensor $antes $aplicado) }))
}

function Revertir-Perfil([hashtable] $Ronda) {
    $perfil = $Ronda.Perfil
    Comprobar-Windows "con el perfil $perfil $(if ($Seguir) { 'después de reiniciar' } else { 'puesto' })"

    # Lo que ha cambiado desde que se aplicó, con el programa cerrado, lo ha cambiado Windows. No se le puede pedir al
    # programa que lo devuelva, pero queda apuntado.
    $justoAntes = Leer-Windows
    $porSuCuenta = @(Comparar-Fotos $Ronda.Aplicado $justoAntes)
    $perdidos = @($porSuCuenta | Where-Object { $Ronda.Guardado -contains $_ })
    $ajenos = @($porSuCuenta | Where-Object { $Ronda.Guardado -notcontains $_ })
    if ($Seguir) {
        Comprobar-Que "${perfil}: los ajustes siguen puestos después de reiniciar" ($perdidos.Count -eq 0) (
            Explicar-Diferencias $perdidos $Ronda.Aplicado $justoAntes)
    }
    if ($ajenos) {
        $resumen.Add("[----] ${perfil}: Windows ha cambiado esto por su cuenta: $(Explicar-Diferencias $ajenos $Ronda.Aplicado $justoAntes)")
    }

    $archivados = @(Get-ChildItem "$datos\backup_revertido_*.json" -ErrorAction SilentlyContinue).Count
    $salida = Usar-Programa '--revertir'
    Comprobar-Que "${perfil}: --revertir termina bien" ($salida.Codigo -eq 0) "código $($salida.Codigo)"
    foreach ($intento in 1..30) {
        if ((Get-Service DiagTrack).Status -eq $Ronda.Telemetria) { break }
        Start-Sleep -Seconds 1 # Windows tarda un momento en arrancar un servicio.
    }
    $final = Leer-Windows
    $diferencias = @(Comparar-Fotos $Ronda.Antes $final | Where-Object { $ajenos -notcontains $_ })
    Comprobar-Que "${perfil}: Registro, servicios, tareas, energía y memoria están igual que al principio" ($diferencias.Count -eq 0) (
        "comparado: $($Ronda.Antes.Count)" + $(if ($diferencias) { '; distinto: ' + (Explicar-Diferencias $diferencias $Ronda.Antes $final) }))
    Comprobar-Que "${perfil}: el servicio de telemetría ha vuelto a como estaba" (
        (Get-Service DiagTrack).Status -eq $Ronda.Telemetria) $Ronda.Telemetria
    Comprobar-Que "${perfil}: el respaldo usado queda archivado" (-not (Test-Path $respaldo) -and
        @(Get-ChildItem "$datos\backup_revertido_*.json").Count -eq $archivados + 1)
    Comprobar-Windows "después de revertir el perfil $perfil"
}

# ---------- Lo que no está en los perfiles ----------

$misApps = Join-Path $env:ProgramFiles 'Prueba de MiOptimizadorWin11'
$runMio = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$runDeTodos = 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run'
$accesoDirecto = Join-Path ([Environment]::GetFolderPath('Startup')) 'Prueba C.lnk'
$marcasMias = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved'
$marcasDeTodos = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved'
$prefetch = 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters'

# Tres programas inventados, uno en cada sitio donde mira Windows. Solo apuntan que se han abierto.
function Crear-AppsDeInicio {
    New-Item -ItemType Directory -Force $misApps | Out-Null
    foreach ($nombre in 'Prueba A', 'Prueba B', 'Prueba C') {
        Add-Type -OutputType WindowsApplication -OutputAssembly "$misApps\$nombre.exe" -TypeDefinition @"
            [assembly: System.Reflection.AssemblyTitle("$nombre")]
            class $($nombre -replace ' ') {
                static void Main(string[] opciones) {
                    System.IO.File.AppendAllText(System.IO.Path.GetTempPath() + "$nombre abierta.txt", "x");
                    if (opciones.Length > 0) System.Threading.Thread.Sleep(600000);
                }
            }
"@
    }
    Set-ItemProperty $runMio 'Prueba A' "`"$misApps\Prueba A.exe`""
    Set-ItemProperty $runDeTodos 'Prueba B' "$misApps\Prueba B.exe" # Sin comillas y con espacios, como hacen algunas.
    $acceso = (New-Object -ComObject WScript.Shell).CreateShortcut($accesoDirecto)
    $acceso.TargetPath = "$misApps\Prueba C.exe"
    $acceso.Save()
}

function Borrar-AppsDeInicio {
    Remove-ItemProperty $runMio 'Prueba A'
    Remove-ItemProperty $runDeTodos 'Prueba B'
    Remove-Item $accesoDirecto, "$env:TEMP\Prueba ? abierta.txt" -ErrorAction SilentlyContinue
    Remove-Item $misApps -Recurse
}

function Leer-Marca([string] $App) {
    $clave = @{ 'Prueba A' = "$marcasMias\Run"; 'Prueba B' = "$marcasDeTodos\Run32"; 'Prueba C' = "$marcasMias\StartupFolder" }[$App]
    $nombre = if ($App -eq 'Prueba C') { 'Prueba C.lnk' } else { $App }
    , (Get-ItemProperty -LiteralPath $clave -ErrorAction SilentlyContinue).$nombre
}

# Cómo las ve Windows en Configuración > Aplicaciones > Inicio: On u Off.
function Leer-InterruptoresDeInicio {
    Abrir-Configuracion 'startupapps'
    $conInterruptor = New-Object Windows.Automation.PropertyCondition ($enPantalla::IsTogglePatternAvailableProperty), $true
    $estados = @{}
    foreach ($intento in 1..60) {
        Start-Sleep -Milliseconds 500
        try {
            foreach ($interruptor in $enPantalla::RootElement.FindAll('Descendants', $conInterruptor)) {
                if ($interruptor.Current.Name -notlike 'Prueba ?') { continue }
                $estados[$interruptor.Current.Name] = "$($interruptor.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)"
            }
        }
        catch { } # La ventana ha cambiado mientras se miraba: se vuelve a mirar.
        if ($estados.Count -eq 3) { break }
    }
    Cerrar-App SystemSettings
    $estados
}

# Esas listas cambian de orden, así que primero se mira qué número tiene lo que se busca.
function Elegir-DeLaLista([string] $Menu, [string] $Que) {
    $lista = Usar-Programa -Teclas $Menu, '0', '', '0'
    if ($lista.Texto -notmatch "\[(\d+)\]\s+$([regex]::Escape($Que))") { throw "«$Que» no sale en la lista de la opción $Menu" }
    Usar-Programa -Teclas $Menu, $matches[1], 'S', '', '0', '', '0'
}

function Probar-Inicio {
    Start-Process "$misApps\Prueba A.exe" 'quedarse'
    $lista = (Usar-Programa -Teclas 'M7', '0', '', '0').Texto
    Cerrar-App 'Prueba A'
    $salen = @('Prueba A', 'Prueba B', 'Prueba C' | Where-Object { $lista -match "$_  \[se abre sola\]" })
    Comprobar-Que 'Inicio: encuentra las apps de los tres sitios y dice cuánta memoria usa la que está abierta' (
        $salen.Count -eq 3 -and $lista -match 'Prueba A  .*\n.*usa \d+ MB de RAM') ($salen -join ', ')
    if ((Get-Item 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run').GetValue('SecurityHealth')) {
        Comprobar-Que 'Inicio: no deja apagar la seguridad de Windows' ($lista -match 'SecurityHealth  \[se abre sola, no tocar\]')
    }

    $antes = Leer-Windows
    'Prueba A', 'Prueba B', 'Prueba C' | ForEach-Object { Elegir-DeLaLista 'M7' $_ | Out-Null }
    $ahora = Leer-Windows
    $marcas = 'Prueba A', 'Prueba B', 'Prueba C' | ForEach-Object { $marca = Leer-Marca $_; "$($marca.Count)/$($marca[0])" }
    $tocado = @(Comparar-Fotos $antes $ahora | Where-Object { $_ -notmatch 'StartupApproved' })
    Comprobar-Que 'Inicio: apaga las tres con la marca de Windows, sin borrarlas de su sitio' (
        @($marcas -eq '12/3').Count -eq 3 -and $tocado.Count -eq 0 -and (Test-Path $accesoDirecto)) (
        "marcas: $($marcas -join ', ')" + $(if ($tocado) { '; distinto: ' + (Explicar-Diferencias $tocado $antes $ahora) }))
    $estados = Leer-InterruptoresDeInicio
    Comprobar-Que 'Inicio: en Configuración también salen apagadas' (@(@($estados.Values) -eq 'Off').Count -eq 3) (
        ($estados.Keys | Sort-Object | ForEach-Object { "${_}: $($estados[$_])" }) -join ', ')

    Elegir-DeLaLista 'M7' 'Prueba B' | Out-Null
    Comprobar-Que 'Inicio: al volver a encender una, no queda ni rastro de la marca' ($null -eq (Leer-Marca 'Prueba B'))
}

function Probar-OpcionalesYRevision {
    Usar-Programa -Teclas 'O', 'S', 'S', 'S', '', 'M3', 'S', 'S', '', '0' | Out-Null
    $aplicado = Leer-Windows
    $guardado = (Get-Content $respaldo -Raw -Encoding UTF8 | ConvertFrom-Json).Entradas
    $sysMain = $guardado | Where-Object Id -eq 'servicio:SysMain'
    $tarea = ($guardado | Where-Object TareaHabilitada | Select-Object -First 1).Id -replace '^tarea:'
    Comprobar-Que 'Opcionales: SysMain queda parado y deshabilitado, y guarda cómo estaba' (
        (Get-Service SysMain).Status -eq 'Stopped' -and $aplicado['servicio:SysMain'] -like 'inicio 4,*' -and
        $sysMain.InicioServicio -eq 2 -and $sysMain.EstabaEnMarcha) "antes: inicio $($sysMain.InicioServicio), en marcha $($sysMain.EstabaEnMarcha)"
    Comprobar-Que 'Opcionales: EnablePrefetcher queda a 0 y guarda el valor anterior' (
        (Get-ItemProperty $prefetch).EnablePrefetcher -eq 0 -and ($guardado | Where-Object Id -like '*|EnablePrefetcher').Valor -eq '3')

    $revisar = Usar-Programa '--revisar'
    Comprobar-Que '--revisar dice que todo sigue como se dejó' ($revisar.Codigo -eq 0 -and $revisar.Texto -match 'Siguen como los dejaste: \d+') (
        "código $($revisar.Codigo)")

    # Lo que hace a veces una actualización de Windows: volver a encender cosas por su cuenta.
    Set-Service SysMain -StartupType Automatic
    Start-Service SysMain
    Set-ItemProperty $prefetch 'EnablePrefetcher' 3
    Enable-ScheduledTask -TaskPath "$(Split-Path $tarea)\" -TaskName (Split-Path $tarea -Leaf) | Out-Null
    Set-ItemProperty "$marcasMias\Run" 'Prueba A' ([byte[]] (2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)) -Type Binary
    $cambiado = Leer-Windows
    $revisar = Usar-Programa '--revisar'
    $vistos = @('Servicio SysMain', 'EnablePrefetcher', $tarea, 'App de inicio: Prueba A' |
            Where-Object { ($revisar.Texto -split 'Han cambiado')[1] -match [regex]::Escape($_) })
    Comprobar-Que '--revisar encuentra lo que ha vuelto a encenderse, y solo eso' (
        $revisar.Codigo -eq 4 -and $vistos.Count -eq 4 -and $revisar.Texto -match 'Han cambiado \(4\)') (
        "código $($revisar.Codigo): $($vistos -join ', ')")
    # La orden para scripts y tareas programadas, escrita como dice el README.
    Push-Location (Split-Path $Exe)
    cmd.exe /c "$(Split-Path $Exe -Leaf) --revisar < NUL" | Out-Null
    $sinNadie = $LASTEXITCODE
    Pop-Location
    Comprobar-Que '--revisar no cambia nada si no hay nadie para contestar' (
        $sinNadie -eq 4 -and @(Comparar-Fotos $cambiado (Leer-Windows)).Count -eq 0) "código $sinNadie"

    $reponer = Usar-Programa -Teclas 'U', 'S', '', '0'
    $diferencias = @(Comparar-Fotos $aplicado (Leer-Windows) | Where-Object { $_ -notlike '*|Prueba A' }) # La marca lleva la hora.
    Comprobar-Que 'El menú avisa al abrirse, y la opción U lo repone con una sola respuesta' (
        $reponer.Texto -match 'ahora no están puestos: 4' -and $diferencias.Count -eq 0 -and (Leer-Marca 'Prueba A')[0] -eq 3 -and
        (Get-Service SysMain).Status -eq 'Stopped') ($diferencias -join '; ')
    Comprobar-Que '--revisar queda conforme después de reponer' ((Usar-Programa '--revisar').Codigo -eq 0)

    Elegir-DeLaLista 'H' 'Desactivar SysMain' | Out-Null
    $ahora = Leer-Windows
    $diferencias = @(Comparar-Fotos $aplicado $ahora | Where-Object { $_ -notlike '*|Prueba A' } | Sort-Object)
    Comprobar-Que 'Deshacer uno: SysMain vuelve a estar en marcha y lo demás sigue igual' (
        (Get-Service SysMain).Status -eq 'Running' -and $ahora['servicio:SysMain'] -like 'inicio 2,*' -and
        @($diferencias | Where-Object { $_ -notin 'servicio:SysMain', 'memoria:compresion' }).Count -eq 0) ($diferencias -join '; ')
}

function Probar-MedicionYTienda {
    Usar-Programa -Teclas 'C', 'S', '', '0' | Out-Null
    $medida = Get-Content "$datos\medicion_antes.json" -Raw | ConvertFrom-Json
    $segunda = Usar-Programa -Teclas 'C', 'N', '', '0'
    $evento = Get-WinEvent -FilterHashtable @{ LogName = 'Microsoft-Windows-Diagnostics-Performance/Operational'; Id = 100 } -MaxEvents 1 -ErrorAction SilentlyContinue
    $arranque = if ($evento) { ([xml]$evento.ToXml()).Event.EventData.Data | Where-Object Name -eq 'BootTime' | ForEach-Object '#text' }
    Comprobar-Que 'Medición: guarda el antes, lo compara y lee lo que tardó el arranque' (
        $medida.Procesos -gt 20 -and $medida.MemoriaPrivada -gt 100MB -and $medida.DiscoLibre -gt 0 -and "$($medida.ArranqueMs)" -eq "$arranque" -and
        $segunda.Texto -match 'Diferencia') "procesos $($medida.Procesos), RAM $([int]($medida.MemoriaPrivada / 1MB)) MB, arranque $($medida.ArranqueMs) ms"

    if ($funcionaba['Microsoft Store'] -ne 'funciona') { return }
    Cerrar-App WinStore.App
    Usar-Programa -Teclas 'T', '4', '0', '', '0' | Out-Null
    $titulo = @(Esperar-EnPantalla 'ProductIdentityTitle')[0].Current.Name
    Comprobar-Que 'Tienda: abre la página de la app elegida' ($titulo -match 'Solitaire') $titulo
    Cerrar-App WinStore.App
}

function Probar-LimpiezaProfunda {
    if ((New-Object -ComObject Microsoft.Update.SystemInfo).RebootRequired) {
        $resumen.Add('[----] Limpieza profunda no se ha podido probar: Windows tiene una actualización esperando a que se reinicie')
        return
    }
    $viejo, $deHoy = 'viejo', 'de-hoy' | ForEach-Object { "$env:windir\SoftwareDistribution\Download\prueba-$_.bin" }
    $grafico = Join-Path (New-Item -ItemType Directory -Force "$env:LOCALAPPDATA\D3DSCache\prueba") 'prueba.bin'
    New-Item -ItemType File -Force $viejo, $deHoy, $grafico | Out-Null
    (Get-Item $viejo).CreationTime = (Get-Item $viejo).LastWriteTime = (Get-Date).AddDays(-3)
    Start-Service wuauserv
    $antes = Leer-Windows
    $puntos = @(Leer-Puntos).Count

    # Hay como mucho tres preguntas. Las S que sobren solo encienden y apagan la simulación en el menú antes de salir.
    $salida = Usar-Programa -Teclas 'L', 'N', 'S', 'S', 'S', 'S', '0'
    $hechas = @([regex]::Matches($salida.Texto, '\[OK\] ((Borrar|Vaciar) .*?:.*)') | ForEach-Object { $_.Groups[1].Value.Trim() })
    Comprobar-Que 'Limpieza profunda: borra las descargas viejas y los gráficos, y respeta lo de hoy' (
        -not (Test-Path $viejo) -and (Test-Path $deHoy) -and -not (Test-Path $grafico) -and $salida.Texto -notmatch '\[X\]') ($hechas -join '; ')
    $diferencias = @(Comparar-Fotos $antes (Leer-Windows))
    Comprobar-Que 'Limpieza profunda: Windows Update queda en marcha, como estaba, y no cambia ningún ajuste' (
        (Get-Service wuauserv).Status -eq 'Running' -and $diferencias.Count -eq 0 -and @(Leer-Puntos).Count -eq $puntos) ($diferencias -join '; ')
    Remove-Item $deHoy
}

function Probar-LoDemas {
    Leer-InterruptoresDeInicio | Out-Null # La primera vez, esa página de Configuración crea carpetas en el Registro.
    $antes = Leer-Windows
    Probar-Inicio
    Probar-OpcionalesYRevision
    Probar-MedicionYTienda
    Probar-LimpiezaProfunda
    $salida = Usar-Programa '--revertir'
    foreach ($intento in 1..30) {
        if ((Get-Service DiagTrack).Status -eq 'Running') { break }
        Start-Sleep -Seconds 1
    }
    $final = Leer-Windows
    $diferencias = @(Comparar-Fotos $antes $final)
    Comprobar-Que 'Al revertir, las apps de inicio, SysMain, Prefetch y lo demás están igual que al principio' (
        $salida.Codigo -eq 0 -and $diferencias.Count -eq 0 -and -not (Test-Path $respaldo)) (Explicar-Diferencias $diferencias $antes $final)
    Comprobar-Windows 'después de probar lo que no está en los perfiles'
}

# ---------- Sin lo que necesita el punto de restauración ----------
# Desde la 2.1.1, si Windows no deja crear el punto, el programa mira por qué sin cambiar nada y lo dice. Aquí se le quita
# de verdad lo que necesita, de uno en uno: el servicio swprv (Proveedor de instantáneas de software de Microsoft) y la
# Protección del sistema. Lo que se toca se deja como estaba aunque algo falle (finally). La consola parte los párrafos
# largos en varias líneas, así que el texto se mira con los espacios juntados.

function Leer-DiscosProtegidos {
    $valor = (Get-ItemProperty -LiteralPath 'Registry::HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SPP\Clients' -ErrorAction SilentlyContinue).'{09F7EDC5-294E-4180-AF6A-FB0E6A0E9513}'
    if ($valor) { $valor -join ' | ' } else { '(no está)' }
}

# Con la Protección del sistema apagada, Windows puede negarse a dar la lista de puntos: entonces cuentan como 0.
function Contar-Puntos { try { @(Leer-Puntos).Count } catch { 0 } }

function Probar-SinPuntoDeRestauracion {
    $disco = $env:SystemDrive # Como «C:». La Protección del sistema es la del disco donde está Windows.
    Enable-ComputerRestore -Drive "$disco\" # Encendida, para que lo único que falte sea el servicio.
    Write-Host "Discos con la Protección del sistema, según Windows: $(Leer-DiscosProtegidos)"

    # Sin swprv. Si estaba en marcha, se para: deshabilitarlo no para lo que ya está funcionando.
    # Los puntos se cuentan antes de quitarlo y después de devolverlo: sin swprv, Windows no da la lista de puntos (en la
    # máquina virtual de la 2.1.1 daba 0 de 16), y contarlos entonces no diría si el programa ha creado alguno.
    $inicioDeSwprv = (Get-Service swprv).StartType
    $puntosAntes = Contar-Puntos
    try {
        Set-Service swprv -StartupType Disabled
        Stop-Service swprv -Force -ErrorAction SilentlyContinue
        try { (Get-Service swprv).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30)) } catch { }
        $parado = "$((Get-Service swprv).Status)"
        $antes = Leer-Windows
        $salida = Usar-Programa '--aplicar-seguro'
        $despues = Leer-Windows
        $sigue = "$((Get-Service swprv).StartType)"
    }
    finally {
        Set-Service swprv -StartupType $inicioDeSwprv
    }
    $puntosDespues = Contar-Puntos
    $texto = $salida.Texto -replace '\s+', ' '
    $diferencias = @(Comparar-Fotos $antes $despues)
    Comprobar-Que 'Sin el servicio swprv: no crea el punto, dice qué servicio es y cómo suele estar, y no sigue' (
        $salida.Codigo -eq 1 -and $texto -match 'Proveedor de instantáneas de software de Microsoft» \(swprv\) está deshabilitado' -and
        $texto -match 'normalmente está en «Manual»' -and $texto -notmatch 'Protección del sistema está apagada') (
        "código $($salida.Codigo), swprv antes de empezar: $parado")
    Comprobar-Que 'Sin el servicio swprv: no lo cambia ni cambia nada, ni crea respaldo ni punto de restauración' (
        $sigue -eq 'Disabled' -and $diferencias.Count -eq 0 -and -not (Test-Path $respaldo) -and $puntosDespues -eq $puntosAntes) (
        "swprv: $sigue; puntos: $puntosAntes → $puntosDespues" + $(if ($diferencias) { '; ' + (Explicar-Diferencias $diferencias $antes $despues) }))

    # Sin la Protección del sistema y sin swprv, con el menú. Donde la Protección nunca se ha encendido, Windows no crea
    # puntos sin ella («ServiceDisabled»): así pasó en la máquina virtual. Pero aquí ya se ha encendido, y apagándola
    # después Windows los sigue creando. Por eso se quita también swprv: así no puede crearlo, y se comprueba que el
    # programa ve la Protección apagada en el disco de Windows, que no ofrece encenderla (no bastaría) y que, si no se
    # elige nada, no cambia nada. Las S contestan que sí a las preguntas del perfil Seguro, que son menos de doce; las que
    # sobren, el menú del punto no las conoce y vuelve a preguntar. Intro es no seguir. El 0 lo recoge el «Pulsa Intro»
    # del final, y después el menú se cierra al no haber más teclas.
    $inicioDeSwprv = (Get-Service swprv).StartType
    $puntosAntes = Contar-Puntos # Antes de quitar nada, por lo mismo que arriba.
    try {
        Disable-ComputerRestore -Drive "$disco\"
        Set-Service swprv -StartupType Disabled
        Stop-Service swprv -Force -ErrorAction SilentlyContinue
        try { (Get-Service swprv).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30)) } catch { }
        Write-Host "Discos con la Protección del sistema, con la del $disco apagada: $(Leer-DiscosProtegidos)"
        $antes = Leer-Windows
        $salida = Usar-Programa -Teclas (@('1') + @('S') * 16 + @('', '0'))
        $despues = Leer-Windows
        $protegidos = Leer-DiscosProtegidos
        $sigue = "$((Get-Service swprv).StartType)"
    }
    finally {
        try { Set-Service swprv -StartupType $inicioDeSwprv } finally { Enable-ComputerRestore -Drive "$disco\" }
    }
    $puntosDespues = Contar-Puntos # Ya con swprv y la Protección devueltos.
    Write-Host "Discos con la Protección del sistema, al terminar: $protegidos"
    $texto = $salida.Texto -replace '\s+', ' '
    $diferencias = @(Comparar-Fotos $antes $despues)
    # Lo que diga el programa de la Protección tiene que ser lo que dice Windows al terminar. Si Windows la ha vuelto a
    # encender él solo al intentar crear el punto, queda apuntado: no lo ha hecho el programa (eso lo mira la segunda).
    $encendida = $protegidos -like "*($($disco.TrimEnd(':'))%3A)*"
    if ($encendida) {
        $resumen.Add("[----] Sin la Protección del sistema: Windows la ha vuelto a encender él solo en el disco $disco al intentar crear el punto")
    }
    $loDeLaProteccion = $(if ($encendida) { $texto -notmatch 'Protección del sistema está apagada' } else {
        $texto -match "La Protección del sistema está apagada en el disco $disco" -and $texto -match 'no hace falta moverlo' -and
        $texto -match "habrá que encender también la Protección del sistema en el disco $disco" })
    Comprobar-Que "Sin la Protección del sistema ni swprv: dice lo mismo que Windows de la Protección en el disco $disco, que da igual dónde esté el programa, y no ofrece encenderla" (
        $loDeLaProteccion -and $texto -match '\(swprv\) está deshabilitado' -and $texto -match '\[V\] Abrir «Servicios» de Windows' -and
        $texto -match '\[C\] Continuar sin punto de restauración' -and $texto -notmatch '\[E\] Encender') (
        $(if (-not $loDeLaProteccion) { "Protección según Windows: $protegidos" } elseif ($texto -match '\[E\] Encender') { 'ofrece encenderla' }))
    Comprobar-Que 'Sin la Protección del sistema ni swprv: si no se elige nada, no cambia nada (tampoco el servicio ni la Protección), ni crea respaldo ni punto de restauración' (
        $texto -match 'Cancelado\. No se ha cambiado nada' -and $texto -notmatch 'Encendiendo la Protección' -and $sigue -eq 'Disabled' -and
        $diferencias.Count -eq 0 -and -not (Test-Path $respaldo) -and $puntosDespues -eq $puntosAntes) (
        "swprv: $sigue; puntos: $puntosAntes → $puntosDespues" + $(if ($diferencias) { '; ' + (Explicar-Diferencias $diferencias $antes $despues) }))

    # Si algo de lo de arriba ha fallado y se ha llegado a cambiar algo, se deshace aquí, para que lo que sigue empiece limpio.
    if (Test-Path $respaldo) {
        Write-Host 'Ha quedado un respaldo: lo revierto antes de seguir.' -ForegroundColor Yellow
        Usar-Programa '--revertir' | Out-Null
        Remove-Item -LiteralPath $respaldo -ErrorAction SilentlyContinue
    }
}

# ---------- Multimedia (MMCSS): O3 y O4 ----------

# Un DWORD tal como lo guarda Windows, sin signo: PowerShell lee 0xFFFFFFFF como el número -1, y aquí sale 4294967295.
# $null si no existe. Si no es un DWORD, sale su tipo y su dato en texto, que no coincide con ningún número.
function Leer-Dword([string] $Ruta, [string] $Nombre) {
    $clave = Get-Item -LiteralPath "Registry::$Ruta" -ErrorAction SilentlyContinue
    if (-not $clave -or $clave.GetValueNames() -notcontains $Nombre) { return $null }
    $tipo = "$($clave.GetValueKind($Nombre))"
    $dato = $clave.GetValue($Nombre, $null, 'DoNotExpandEnvironmentNames')
    if ($tipo -ne 'DWord') { return "$tipo $dato" }
    [BitConverter]::ToUInt32([BitConverter]::GetBytes([int32] $dato), 0)
}

# Como lo enseña el programa: a partir de 10, también en hexadecimal.
function Describir-Dword($Valor) {
    if ($null -eq $Valor) { 'no existe' }
    elseif ($Valor -is [uint32] -and $Valor -gt 9) { '{0} (0x{0:X})' -f $Valor }
    else { "$Valor" }
}

# O3 y O4 abren un submenú: [1] y [2] son los dos valores, [3] la configuración rápida y [0] volver. Después hay como mucho
# cuatro preguntas: «¿Lo incluyo?» si la opción la tiene, «¿Aplico ahora…?» y, si no se puede crear el punto de
# restauración, las dos de siempre. La S siguiente cierra la pausa, y las que sobren solo encienden y apagan la simulación
# en el menú antes de salir.
function Elegir-Multimedia([string] $Menu, [string] $Opcion) {
    Usar-Programa -Teclas (@($Menu, $Opcion) + @('S') * 5 + @('0'))
}

# O4 quita el límite de red (0xFFFFFFFF) y O3 deja la reserva de procesador en 10. Cada valor se mira desde fuera; después
# se comprueba que el programa los lee igual que Windows y que --revertir deja los dos como estaban. Empieza y acaba sin
# respaldo.
function Probar-Multimedia {
    $red, $reserva = 'NetworkThrottlingIndex', 'SystemResponsiveness'
    $antes = Leer-Windows
    $redAntes = Leer-Dword $multimedia $red
    $reservaAntes = Leer-Dword $multimedia $reserva
    Write-Host "Multimedia al empezar: $red = $(Describir-Dword $redAntes), $reserva = $(Describir-Dword $reservaAntes)"

    # Si ya está como se quiere, primero se pone el otro valor: así el programa escribe de verdad lo que se prueba.
    if ($redAntes -eq [uint32]::MaxValue) { Elegir-Multimedia 'O4' '1' | Out-Null }
    $salida = Elegir-Multimedia 'O4' '2'
    $conRed = Leer-Windows
    $leido = Leer-Dword $multimedia $red
    $otros = @(Comparar-Fotos $antes $conRed | Where-Object { $_ -ne "registro:$multimedia|$red" })
    Comprobar-Que "Multimedia, O4: $red queda en 4294967295 (0xFFFFFFFF) y no cambia nada más" (
        $salida.Codigo -eq 0 -and $leido -eq [uint32]::MaxValue -and $otros.Count -eq 0 -and
        $salida.Texto -match 'quedará: 4294967295 \(0xFFFFFFFF\)') (
        "código $($salida.Codigo), leído desde fuera: $(Describir-Dword $leido)" +
        $(if ($otros) { '; distinto: ' + (Explicar-Diferencias $otros $antes $conRed) }))

    if ($reservaAntes -eq 10) { Elegir-Multimedia 'O3' '1' | Out-Null }
    $salida = Elegir-Multimedia 'O3' '2'
    $conLosDos = Leer-Windows
    $leido = Leer-Dword $multimedia $reserva
    $otros = @(Comparar-Fotos $conRed $conLosDos | Where-Object { $_ -ne "registro:$multimedia|$reserva" })
    Comprobar-Que "Multimedia, O3: $reserva queda en 10 y no cambia nada más" (
        $salida.Codigo -eq 0 -and $leido -eq 10 -and $otros.Count -eq 0 -and $salida.Texto -match 'quedará: 10 \(0x0?A\)') (
        "código $($salida.Codigo), leído desde fuera: $(Describir-Dword $leido)" +
        $(if ($otros) { '; distinto: ' + (Explicar-Diferencias $otros $conRed $conLosDos) }))

    # Si el programa leyera el DWORD con signo, --revisar daría 0xFFFFFFFF por perdido y --estado enseñaría otro número.
    $revisar = Usar-Programa '--revisar'
    $estado = Usar-Programa '--estado'
    $revisarBien = $revisar.Codigo -eq 0 -and $revisar.Texto -match 'Siguen como los dejaste: 2\.'
    $estadoBien = $estado.Codigo -eq 0 -and $estado.Texto -match '4294967295 \(0xFFFFFFFF\)'
    Comprobar-Que 'Multimedia: el programa lee los dos valores igual que Windows (--revisar y --estado)' (
        $revisarBien -and $estadoBien) (
        "--revisar: código $($revisar.Codigo)$(if (-not $revisarBien) { ', no dice que sigan los 2' }); " +
        "--estado: código $($estado.Codigo)$(if (-not $estadoBien) { ', no enseña 4294967295 (0xFFFFFFFF)' })")

    $revertir = Usar-Programa '--revertir'
    $final = Leer-Windows
    $diferencias = @(Comparar-Fotos $antes $final)
    $redFinal = Leer-Dword $multimedia $red
    $reservaFinal = Leer-Dword $multimedia $reserva
    Comprobar-Que 'Multimedia: --revertir deja los dos valores exactamente como estaban, y sin respaldo' (
        $revertir.Codigo -eq 0 -and "$redFinal" -eq "$redAntes" -and "$reservaFinal" -eq "$reservaAntes" -and
        $diferencias.Count -eq 0 -and -not (Test-Path $respaldo)) (
        "código $($revertir.Codigo); ${red}: antes $(Describir-Dword $redAntes), ahora $(Describir-Dword $redFinal); " +
        "${reserva}: antes $(Describir-Dword $reservaAntes), ahora $(Describir-Dword $reservaFinal)" +
        $(if ($diferencias) { '; distinto: ' + (Explicar-Diferencias $diferencias $antes $final) }))
}

Start-Transcript -Path (Join-Path $PSScriptRoot 'resultado.log') -Append:$Seguir | Out-Null
trap { Write-Host "La prueba se ha parado por un error: $_ $($_.InvocationInfo.PositionMessage)" -ForegroundColor Red; break }

if ($Seguir) {
    Unregister-ScheduledTask -TaskName $tareaParaSeguir -Confirm:$false
    $guardada = Import-Clixml $aMedias
    Remove-Item $aMedias
    $guardada.Resumen | ForEach-Object { $resumen.Add($_) }
    $comienzo = $guardada.Comienzo
    $funcionaba = $guardada.Funcionaba
    $ronda = $guardada.Ronda
    Write-Host 'Sigo con la prueba. Espero un minuto a que Windows termine de arrancar...'
    Start-Sleep -Seconds 60
    $abiertas = @('Prueba A', 'Prueba B', 'Prueba C' | Where-Object { Test-Path "$env:TEMP\$_ abierta.txt" })
    Comprobar-Que 'Inicio: al reiniciar se abren las apps activadas y no la apagada' ("$abiertas" -eq 'Prueba B Prueba C') "se han abierto: $($abiertas -join ', ')"
    Comprobar-Que 'Opcionales: SysMain sigue parado después de reiniciar' ((Get-Service SysMain).Status -eq 'Stopped')
    Revertir-Perfil $ronda
}
else {
    # ---------- Cómo está la máquina antes de empezar ----------

    # GitHub trae apagado lo que un Windows 11 normal trae encendido: así la prueba puede apagarlo y devolverlo.
    if ($env:GITHUB_ACTIONS -eq 'true') {
        Set-Service DiagTrack -StartupType Automatic
        Start-Service DiagTrack
        '\Microsoft\Windows\Application Experience\', '\Microsoft\Windows\Customer Experience Improvement Program\',
        '\Microsoft\Windows\DiskDiagnostic\' | ForEach-Object { Get-ScheduledTask -TaskPath $_ } | Enable-ScheduledTask | Out-Null
        powercfg.exe /setactive SCHEME_BALANCED
    }

    $version = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    $proteccion = Get-CimInstance Win32_SystemDriver -Filter "Name='UCPD'"
    Write-Host "Windows: $($version.EditionID) $($version.DisplayVersion), compilación $($version.CurrentBuildNumber).$($version.UBR), $env:PROCESSOR_ARCHITECTURE"
    Write-Host "Protección de ajustes de Windows (UCPD): $(if ($proteccion) { $proteccion.State } else { 'no existe' })"
    $funcionaba = Probar-Windows
    foreach ($que in $funcionaba.Keys) {
        Write-Host "${que}: $($funcionaba[$que])"
        if ($funcionaba[$que] -ne 'funciona') {
            $resumen.Add("[----] $que no se ha podido probar: ya antes de empezar, $($funcionaba[$que])")
        }
    }
    $comienzo = Get-Date
    $antes = Leer-Windows

    # ---------- 1. El menú, con la simulación encendida ----------

    # S enciende la simulación. Después, cada opción con su Intro para continuar: P, O3 y O4 se cierran antes con 0 en su
    # submenú, y A (la auditoría de seguridad) solo mira. Al quedarse sin teclas, el programa contesta que no a lo que
    # pregunte y se cierra.
    $menu = Usar-Programa -Teclas 'S', 'M1', '', 'V', '', 'P', '0', '', 'O3', '0', '', 'O4', '0', '', 'A', '', 'R', '', '2'
    $diferencias = @(Comparar-Fotos $antes (Leer-Windows))
    $partes = 'SE ABREN SOLAS AL ENCENDER', 'Seguridad del dispositivo', 'Solo OverlayTestMode = 5', 'No hay nada que revertir',
        'PERFIL GAMING', 'pero no se ha escrito nada', 'SystemResponsiveness', 'NetworkThrottlingIndex'
    $faltan = @($partes | Where-Object { $menu.Texto -notmatch $_ })
    $desconocida = $menu.Texto -match 'No conozco esa opción' # Todas las teclas de arriba tienen que existir en el menú.
    Comprobar-Que 'El menú funciona de principio a fin' ($menu.Codigo -eq 0 -and $faltan.Count -eq 0 -and -not $desconocida) (
        "código $($menu.Codigo)" + $(if ($faltan) { '; no aparece: ' + ($faltan -join ', ') }) +
        $(if ($desconocida) { '; alguna de las teclas no la conoce' }))
    Comprobar-Que 'El menú no cambia nada con la simulación encendida' ($diferencias.Count -eq 0) ($diferencias -join '; ')

    # ---------- 2. Simular ----------

    $puntosAntes = @(Leer-Puntos).Count
    $simular = Usar-Programa '--simular'
    $diferencias = @(Comparar-Fotos $antes (Leer-Windows))
    Comprobar-Que '--simular termina bien' ($simular.Codigo -eq 0) "código $($simular.Codigo)"
    Comprobar-Que '--simular no cambia nada' ($diferencias.Count -eq 0) ($diferencias -join '; ')
    Comprobar-Que '--simular no crea ni respaldo ni punto de restauración' (
        -not (Test-Path $respaldo) -and @(Leer-Puntos).Count -eq $puntosAntes)

    # ---------- 2b. La auditoría de seguridad: solo mira ----------

    # --seguridad es su nombre de antes y tiene que seguir valiendo. El informe se guarda en la carpeta temporal, que no
    # está en la foto, y sin los nombres del equipo y de la cuenta.
    $informe = Join-Path $env:TEMP 'MiOptimizadorWin11-auditoria.md'
    Remove-Item -LiteralPath $informe -ErrorAction SilentlyContinue
    $antesDeAuditar = Leer-LoQueMiraLaAuditoria
    $puntosAntes = @(Leer-Puntos).Count
    $seguridad = Usar-Programa '--seguridad'
    $auditar = Usar-Programa '--auditar', '--anonimo', '--guardar', $informe
    $despues = Leer-LoQueMiraLaAuditoria
    $diferencias = @(Comparar-Fotos $antesDeAuditar $despues)
    Comprobar-Que '--seguridad y --auditar terminan bien' ($seguridad.Codigo -eq 0 -and $auditar.Codigo -eq 0) (
        "códigos $($seguridad.Codigo) y $($auditar.Codigo)")

    $texto = if (Test-Path -LiteralPath $informe) { [IO.File]::ReadAllText($informe) } else { '' }
    $nombres = @($env:COMPUTERNAME, $env:USERNAME | Where-Object {
        $_.Length -ge 3 -and $texto -match "(?i)(?<![\p{L}\p{N}_-])$([regex]::Escape($_))(?![\p{L}\p{N}_-])" })
    Comprobar-Que '--auditar --anonimo --guardar deja el informe sin el nombre del equipo ni el de la cuenta' (
        $texto -match '^# Auditoría de seguridad' -and $texto -match '\\\[EQUIPO\\\]' -and $nombres.Count -eq 0) $(
        if (-not $texto) { "no ha guardado $informe" } elseif ($nombres) { 'aparece: ' + ($nombres -join ', ') })
    Remove-Item -LiteralPath $informe -ErrorAction SilentlyContinue

    Comprobar-Que ('--seguridad y --auditar no cambian nada (Registro, servicios, tareas, WMI ni archivos), ni crean ' +
        'respaldo ni punto de restauración') (
        $diferencias.Count -eq 0 -and -not (Test-Path $respaldo) -and @(Leer-Puntos).Count -eq $puntosAntes) (
        Explicar-Diferencias $diferencias $antesDeAuditar $despues)

    # ---------- 2c. La ventana, sola (solo con -Gui) ----------

    if ($Gui) {
        $antesDeLaVentana = Leer-Windows
        $puntosAntes = @(Leer-Puntos).Count
        $ventana = Usar-Ventana
        $despues = Leer-Windows
        $diferencias = @(Comparar-Fotos $antesDeLaVentana $despues)
        Comprobar-Que 'La ventana: --autoprueba recorre sus páginas, guarda al menos 7 capturas y termina bien' (
            $ventana.Codigo -eq 0 -and $ventana.Capturas -ge 7) "código $($ventana.Codigo), capturas: $($ventana.Capturas)"
        Comprobar-Que 'La ventana: --autoprueba no cambia nada, ni crea respaldo ni punto de restauración' (
            $diferencias.Count -eq 0 -and -not (Test-Path $respaldo) -and @(Leer-Puntos).Count -eq $puntosAntes) (
            Explicar-Diferencias $diferencias $antesDeLaVentana $despues)
    }

    # ---------- 2d. Sin lo que necesita el punto de restauración ----------

    Probar-SinPuntoDeRestauracion

    # ---------- 3. Perfil Seguro ----------

    $seguro = Aplicar-Perfil 'Seguro' -Opcion '--aplicar-seguro'
    Comprobar-Sensor $seguro
    Revertir-Perfil $seguro

    # ---------- 4. Lo que no está en los perfiles ----------

    Crear-AppsDeInicio
    Probar-LoDemas

    # ---------- 4b. Multimedia (MMCSS): O3 y O4 ----------

    Probar-Multimedia

    # ---------- 5. Perfil Gaming, contestando que sí a todo ----------

    $sobrantes = 'Microsoft.BingNews', 'Microsoft.BingWeather', 'Microsoft.Getstarted', 'Microsoft.MicrosoftSolitaireCollection',
        'Microsoft.People', 'Microsoft.WindowsFeedbackHub', 'Microsoft.GetHelp'
    $apps = @(Leer-Apps)
    $viejos, $deHoy = 'viejo', 'de-hoy' | ForEach-Object { , ("$env:TEMP\prueba-$_.tmp", "$env:windir\Temp\prueba-$_.tmp") }
    New-Item -ItemType File -Force -Path ($viejos + $deHoy) | Out-Null
    Get-Item $viejos | ForEach-Object { $_.CreationTime = $_.LastWriteTime = (Get-Date).AddDays(-3) }

    # Hay como mucho doce preguntas. Las S que sobren solo encienden y apagan la simulación en el menú antes de salir.
    $ronda = Aplicar-Perfil 'Gaming' -Teclas (@('2') + @('S') * 12 + @('0'))
    Comprobar-Sensor $ronda

    $quedan = @(Leer-Apps)
    $quitadas = @($apps | Where-Object { $quedan -notcontains $_ })
    Comprobar-Que 'Gaming: quita las apps sobrantes y ninguna más' (
        @($quitadas | Where-Object { $sobrantes -notcontains $_ }).Count -eq 0 -and
        @($quedan | Where-Object { $sobrantes -contains $_ }).Count -eq 0) (
        "quitadas: $(if ($quitadas) { $quitadas -join ', ' } else { 'no había ninguna' })")
    Comprobar-Que 'Gaming: borra los temporales viejos y respeta los de hoy' (
        @(Test-Path $viejos) -notcontains $true -and @(Test-Path $deHoy) -notcontains $false)
    Remove-Item $deHoy -ErrorAction SilentlyContinue

    # Encima, los opcionales y una app de inicio apagada: así se prueba también que todo junto se revierte bien.
    Usar-Programa -Teclas 'O', 'S', 'S', 'S', '', '0' | Out-Null
    Elegir-DeLaLista 'M7' 'Prueba A' | Out-Null
    $ronda.Aplicado = Leer-Windows
    $ronda.Guardado = @((Get-Content $respaldo -Raw -Encoding UTF8 | ConvertFrom-Json).Entradas.Id)

    if ($Reiniciar) {
        Remove-Item "$env:TEMP\Prueba ? abierta.txt" -ErrorAction SilentlyContinue
        @{ Resumen = $resumen; Comienzo = $comienzo; Funcionaba = $funcionaba; Ronda = $ronda } | Export-Clixml $aMedias -Depth 5
        $cuenta = "$env:USERDOMAIN\$env:USERNAME"
        Register-ScheduledTask -TaskName $tareaParaSeguir -Force `
            -Action (New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-ExecutionPolicy Bypass -File `"$PSCommandPath`" -Exe `"$Exe`" -Seguir") `
            -Trigger (New-ScheduledTaskTrigger -AtLogOn -User $cuenta) `
            -Principal (New-ScheduledTaskPrincipal -UserId $cuenta -LogonType Interactive -RunLevel Highest) `
            -Settings (New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries) | Out-Null
        Write-Host "`nReinicio la máquina con el perfil Gaming puesto. Inicia sesión y la prueba seguirá sola." -ForegroundColor Cyan
        Stop-Transcript | Out-Null
        Restart-Computer -Force
        exit 0
    }
    Revertir-Perfil $ronda
}

Borrar-AppsDeInicio

# ---------- Resultado ----------

$fallos = @($resumen -like '`[MAL]*').Count
Write-Host "`n########## RESUMEN" -ForegroundColor Cyan
$resumen | ForEach-Object { Write-Host $_ }
$deWindows = @(Leer-CambiosDeWindows) -replace '^servicio:'
if ($deWindows) { Write-Host "Servicios que ha cambiado Windows por su cuenta mientras tanto: $($deWindows -join ', ')" }
$hechas = @($resumen -notlike '`[----]*').Count
Write-Host $(if ($fallos) { "`nHAN FALLADO $fallos DE $hechas COMPROBACIONES" } else { "`nTODO BIEN: $hechas comprobaciones" })
Stop-Transcript | Out-Null
if ($Seguir) { Read-Host 'Pulsa Intro para cerrar esta ventana' | Out-Null }
exit ([int]($fallos -gt 0))
