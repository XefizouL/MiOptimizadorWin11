<#
.SYNOPSIS
    Prueba completa de MiOptimizadorWin11.exe en un Windows 11 de usar y tirar.

.DESCRIPTION
    Recorre el menú, simula, y después aplica y revierte los dos perfiles: el Seguro, y el Gaming contestando que sí a todo,
    también a quitar apps y a borrar temporales. Tras cada paso mira cómo ha quedado Windows desde fuera, con PowerShell, sin
    fiarse de lo que diga el programa, y comprueba que lo importante sigue funcionando.

    Cambia Windows de verdad, así que solo funciona dentro de una máquina virtual. Si es tuya, crea antes un punto de
    control en Hyper-V para poder volver atrás. Dentro de la máquina virtual, abre PowerShell como administrador y escribe:

        powershell -ExecutionPolicy Bypass -File .\ProbarEnWindows11.ps1 -Exe .\MiOptimizadorWin11.exe -Reiniciar

    Con -Reiniciar, la máquina se reinicia con el perfil Gaming puesto, porque muchos ajustes no hacen efecto hasta entonces.
    Inicia sesión otra vez y la prueba sigue sola. No uses la máquina mientras dura: abre y cierra ventanas.

    Todo queda escrito en resultado.log, junto a este archivo. Código de salida: 0 si todo ha ido bien, 1 si algo ha fallado.
#>
param(
    [Parameter(Mandatory)] [string] $Exe,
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
    powercfg.exe /list | Select-String '[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}' |
        ForEach-Object { $foto["plan:$($_.Matches[0].Value)"] = 'existe' }
    $foto['memoria:compresion'] = "$((Get-MMAgent -ErrorAction SilentlyContinue).MemoryCompression)"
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

# Espera a que aparezca en Configuración algo con uno de esos nombres internos, que son iguales en todos los idiomas.
function Esperar-EnConfiguracion([string[]] $Nombres) {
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
    if (@(Esperar-EnConfiguracion 'AppOptionsButton').Count) { 'funciona' } else { 'no sale ninguna app en la lista' }
}

# La enciende con su botón, espera a que Windows la dé por encendida y la deja como estaba.
function Probar-LuzNocturna {
    Abrir-Configuracion 'nightlight'
    $encender, $apagar = 'On', 'Off' | ForEach-Object { "SystemSettings_Display_BlueLight_ManualToggle${_}_Button" }
    $boton = @(Esperar-EnConfiguracion $encender, $apagar)[0]
    if (-not $boton) { return 'no sale el botón' }
    if (-not $boton.Current.IsEnabled) { return 'Windows no la ofrece con esta pantalla' }
    $alEmpezar = $boton.Current.AutomationId
    foreach ($siguiente in ($encender, $apagar -ne $alEmpezar)[0], $alEmpezar) {
        $boton.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
        $boton = @(Esperar-EnConfiguracion $siguiente)[0]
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

# Sin opción se abre el menú, y las teclas son lo que escribiría una persona.
function Usar-Programa([string] $Opcion, [string[]] $Teclas) {
    Write-Host "`n########## MiOptimizadorWin11.exe $(if ($Opcion) { $Opcion } else { '(menú)' })" -ForegroundColor Cyan
    $lineas = if ($Opcion) { & $Exe $Opcion } else { $Teclas | & $Exe }
    $codigo = $LASTEXITCODE
    $lineas | Out-Host
    [pscustomobject]@{ Codigo = $codigo; Texto = $lineas -join "`n" }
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

    # S enciende la simulación. Después, cada opción con su Intro para continuar. Al quedarse sin teclas, el programa
    # contesta que no a lo que pregunte y se cierra.
    $menu = Usar-Programa -Teclas 'S', 'M1', '', 'V', '', 'P', '0', '', 'R', '', '2'
    $diferencias = @(Comparar-Fotos $antes (Leer-Windows))
    $partes = 'SE ABREN SOLAS AL ENCENDER', 'Seguridad del dispositivo', 'Solo OverlayTestMode = 5', 'No hay nada que revertir',
        'PERFIL GAMING', 'pero no se ha escrito nada'
    $faltan = @($partes | Where-Object { $menu.Texto -notmatch $_ })
    Comprobar-Que 'El menú funciona de principio a fin' ($menu.Codigo -eq 0 -and $faltan.Count -eq 0) (
        "código $($menu.Codigo)" + $(if ($faltan) { '; no aparece: ' + ($faltan -join ', ') }))
    Comprobar-Que 'El menú no cambia nada con la simulación encendida' ($diferencias.Count -eq 0) ($diferencias -join '; ')

    # ---------- 2. Simular ----------

    $puntosAntes = @(Leer-Puntos).Count
    $simular = Usar-Programa '--simular'
    $diferencias = @(Comparar-Fotos $antes (Leer-Windows))
    Comprobar-Que '--simular termina bien' ($simular.Codigo -eq 0) "código $($simular.Codigo)"
    Comprobar-Que '--simular no cambia nada' ($diferencias.Count -eq 0) ($diferencias -join '; ')
    Comprobar-Que '--simular no crea ni respaldo ni punto de restauración' (
        -not (Test-Path $respaldo) -and @(Leer-Puntos).Count -eq $puntosAntes)

    # ---------- 3. Perfil Seguro ----------

    Revertir-Perfil (Aplicar-Perfil 'Seguro' -Opcion '--aplicar-seguro')

    # ---------- 4. Perfil Gaming, contestando que sí a todo ----------

    $sobrantes = 'Microsoft.BingNews', 'Microsoft.BingWeather', 'Microsoft.Getstarted', 'Microsoft.MicrosoftSolitaireCollection',
        'Microsoft.People', 'Microsoft.WindowsFeedbackHub', 'Microsoft.GetHelp'
    $apps = @(Leer-Apps)
    $viejos, $deHoy = 'viejo', 'de-hoy' | ForEach-Object { , ("$env:TEMP\prueba-$_.tmp", "$env:windir\Temp\prueba-$_.tmp") }
    New-Item -ItemType File -Force -Path ($viejos + $deHoy) | Out-Null
    Get-Item $viejos | ForEach-Object { $_.CreationTime = $_.LastWriteTime = (Get-Date).AddDays(-3) }

    # Hay como mucho doce preguntas. Las S que sobren solo encienden y apagan la simulación en el menú antes de salir.
    $ronda = Aplicar-Perfil 'Gaming' -Teclas (@('2') + @('S') * 12 + @('0'))

    $quedan = @(Leer-Apps)
    $quitadas = @($apps | Where-Object { $quedan -notcontains $_ })
    Comprobar-Que 'Gaming: quita las apps sobrantes y ninguna más' (
        @($quitadas | Where-Object { $sobrantes -notcontains $_ }).Count -eq 0 -and
        @($quedan | Where-Object { $sobrantes -contains $_ }).Count -eq 0) (
        "quitadas: $(if ($quitadas) { $quitadas -join ', ' } else { 'no había ninguna' })")
    Comprobar-Que 'Gaming: borra los temporales viejos y respeta los de hoy' (
        @(Test-Path $viejos) -notcontains $true -and @(Test-Path $deHoy) -notcontains $false)
    Remove-Item $deHoy -ErrorAction SilentlyContinue

    if ($Reiniciar) {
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
