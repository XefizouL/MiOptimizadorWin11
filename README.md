# MiOptimizadorWin11

[![Compilación](https://github.com/XefizouL/MiOptimizadorWin11/actions/workflows/build.yml/badge.svg)](https://github.com/XefizouL/MiOptimizadorWin11/actions/workflows/build.yml)

Un programa para Windows 11 que quita publicidad, reduce los datos que Windows envía a Microsoft y ajusta el equipo para
trabajar o jugar. Es un solo archivo `.exe` con menú en español: no se instala y no necesita nada más.

Antes de cambiar algo te enseña exactamente qué va a tocar en tu equipo. Todos los ajustes que cambia se pueden deshacer, y
lo que no tiene vuelta atrás (quitar apps o borrar temporales) te lo pregunta antes.

Es gratis y de código abierto, con [licencia MIT](LICENSE).

## Descargar

### [Descargar la última versión](https://github.com/XefizouL/MiOptimizadorWin11/releases/latest)

1. En esa página, en el apartado **Assets**, pulsa `MiOptimizadorWin11.exe`. Puede bajarlo cualquiera: no hace falta tener
   cuenta de GitHub.
2. Abre el archivo. Windows pedirá permiso de administrador.

### Comprobar la descarga

Es opcional, pero así sabes que tu archivo es idéntico al que compiló GitHub. Baja también
`MiOptimizadorWin11.exe.sha256`: contiene la huella del programa, un código que cambia si el archivo cambia. En la carpeta
donde estén los dos, haz clic derecho en un hueco, elige **Abrir en Terminal** y escribe:

```powershell
(Get-FileHash .\MiOptimizadorWin11.exe).Hash -eq (Get-Content .\MiOptimizadorWin11.exe.sha256).Split(' ')[0]
```

Si responde `True`, es el mismo archivo. Si responde `False`, no lo abras: bórralo y descárgalo otra vez.

### Si Windows avisa o lo bloquea

El programa no lleva firma digital, que es un certificado de pago que identifica al autor. Por eso:

- **SmartScreen** puede mostrar «Windows protegió su PC». Si lo has descargado de aquí, pulsa **Más información** y
  después **Ejecutar de todas formas**.
- **El Control inteligente de aplicaciones** (Smart App Control), si lo tienes activado, puede bloquearlo del todo y no
  deja hacer excepciones. No te recomiendo apagarlo solo por este programa.

## Usarlo

Al abrirlo analiza tu equipo sin cambiar nada. Después puedes elegir:

| Opción | Qué hace |
| --- | --- |
| `1` | Perfil **Seguro**, para cualquier PC |
| `2` | Perfil **Gaming**: el Seguro más los ajustes de energía y de juegos |
| `M1` a `M6` | Solo un módulo |
| `M7` | Apps que se abren solas al encender: cuánta RAM usa cada una, y apagarlas o volver a encenderlas |
| `O` | Ajustes de riesgo, SysMain y Prefetch. No están en ningún perfil |
| `L` | Limpieza profunda del disco. Te dice cuánto ocupa cada cosa antes de preguntarte |
| `P` | Solución de parpadeos de pantalla (MPO) |
| `V` | Explica la Integridad de memoria (VBS); no la cambia |
| `C` | Mide la RAM, los procesos, el disco y el arranque, para comparar antes y después |
| `U` | Busca lo que una actualización de Windows haya vuelto a encender y te ofrece apagarlo otra vez |
| `H` | Deshace **un solo** ajuste |
| `R` | **Revierte** todo al estado original |
| `T` | Abre Microsoft Store para volver a instalar una app quitada |
| `S` | Enciende la **simulación**: ves lo que haría sin que cambie nada |

Las opciones `M7`, `O`, `L`, `C`, `U`, `H` y `T`, y la orden `--revisar`, son de la versión 1.1.0. Si no las ves, la tuya es
anterior.

La primera vez, pulsa `S` y prueba así el perfil que quieras.

## Deshacer los cambios

Antes de cambiar nada, el programa crea un punto de restauración de Windows y guarda cómo estaba cada cosa en
`C:\ProgramData\MiOptimizadorWin11\backup_original.json`. Da igual que muevas o borres el `.exe`: descárgalo otra vez,
pulsa `R` y todo vuelve a su sitio. Si solo te molesta un ajuste, pulsa `H` y elige cuál.

No borres esa carpeta antes de revertir. Ahí está también `optimizador_log.txt`, con todo lo que ha hecho el programa.

**Lo que no puede devolver:** las apps quitadas, los archivos borrados en las limpiezas y las capturas de Recall. El programa
te lo pregunta antes de hacer cada una. Las apps se reinstalan desde Microsoft Store (la opción `T` abre la página de cada
una), salvo quizá **Sugerencias** y **Contactos**, porque Microsoft las ha retirado.

## Si una actualización de Windows cambia algo

Algunas actualizaciones vuelven a encender cosas. El programa no se queda vigilando, porque gastaría memoria: cada vez que
lo abres compara tu equipo con lo que aplicaste y te avisa si algo ha cambiado. La opción `U` te enseña qué es y, si dices
que sí, vuelve a poner solo eso.

## Qué cambia

- **Apps sobrantes, publicidad e IA:** quita Noticias, El Tiempo, Sugerencias, Solitario, Contactos y Centro de
  opiniones. Apaga los anuncios, el Copilot integrado, los Widgets y la búsqueda de Bing en Inicio. Antes de quitar
  apps, Recall o el servicio de IA local, te pregunta.
- **Telemetría y segundo plano:** reduce los datos que se envían a Microsoft, impide que Edge se quede trabajando por
  detrás y deja de compartir las actualizaciones descargadas con otros equipos.
- **Energía** (solo Gaming): plan de alto rendimiento y programas sin freno. En portátiles avisa de la batería y pide
  confirmación. En los que usan el reposo moderno (S0) no cambia el plan: ofrece el modo **Mejor rendimiento** de Windows,
  y solo con el cargador puesto.
- **Juegos** (solo Gaming): apaga la grabación oculta y activa el Modo Juego y las optimizaciones gráficas.
- **Almacenamiento:** borra los temporales de más de 24 horas y activa el Sensor de almacenamiento solo para temporales.

Esto no está en los perfiles; solo se hace si entras en su opción:

- **Apps de inicio** (`M7`): las apaga igual que el Administrador de tareas, sin desinstalarlas. No deja apagar tu antivirus,
  nada de Windows ni los programas del fabricante de tu sonido, tu gráfica, tu teclado o tu ratón. Ojo: si el teclado o el
  ratón usan el controlador genérico de Windows, no puede saber de quién son.
- **SysMain y Prefetch** (`O`): pueden ayudar con un disco lento o poca RAM. En un SSD rápido no suelen acelerar nada, y tus
  apps pueden tardar algo más en abrirse. Con SysMain apagado, Windows tampoco comprime la memoria.
- **Limpieza profunda** (`L`): descargas de Windows Update, caché de Optimización de distribución, caché de gráficos de
  DirectX y versiones antiguas de las piezas de Windows.

**Lo que nunca apaga ni quita:** Microsoft Defender, SmartScreen, Windows Update, Microsoft Store, Xbox y el archivo de
paginación. Tampoco toca los servicios `CDPSvc` y `CDPUserSvc` ni la configuración de arranque (`bcdedit`). La única
excepción es una pausa: si aceptas borrar las descargas de Windows Update, lo para mientras borra y lo deja como estaba.

## Avisos importantes

- **Widgets y búsqueda:** las versiones recientes de Windows protegen los Widgets con un controlador llamado UCPD y no dejan
  que otros programas los apaguen. El programa lo comprueba, te lo dice y sigue con lo demás. Apágalos tú en
  **Configuración > Personalización > Barra de tareas**. En algunas versiones pasa también con las imágenes del buscador:
  verás una línea roja con el motivo y el resto seguirá funcionando.
- **Logros de Xbox:** al apagar el servicio de telemetría `DiagTrack`, algunos juegos de Xbox para PC pueden dejar de
  anotar logros. Si juegas a ellos, pulsa `R` para volver a encenderlo.
- **Próxima versión de Windows:** una de las tareas de telemetría comprueba si tu equipo puede recibirla. Sin ella,
  Windows Update podría tardar en ofrecértela. Las actualizaciones de seguridad siguen llegando.
- **No esperes milagros:** en un PC moderno, la mayoría de estos ajustes dan más tranquilidad que velocidad.

## Sin menú

Para automatizar o hacer pruebas. Abre antes la consola como administrador.

| Orden | Qué hace |
| --- | --- |
| `MiOptimizadorWin11.exe --estado` | Enseña el equipo y cómo está cada ajuste. No cambia nada |
| `MiOptimizadorWin11.exe --simular` | Enseña lo que haría el perfil Seguro. No cambia nada |
| `MiOptimizadorWin11.exe --aplicar-seguro` | Aplica el perfil Seguro |
| `MiOptimizadorWin11.exe --revisar` | Enseña qué ajustes ya no están como los dejaste y pregunta si los vuelve a poner |
| `MiOptimizadorWin11.exe --revertir` | Devuelve todo al estado original |

Las dos primeras solo escriben en `optimizador_log.txt`, el registro de actividad del programa. `--revisar` es la única que
espera tu respuesta. Para usarla en un script sin que pregunte: `cmd /c "MiOptimizadorWin11.exe --revisar < NUL"`. En una
tarea programada, pon además la carpeta del programa en **Iniciar en** y marca **Ejecutar con los privilegios más altos**.

`--aplicar-seguro` no pregunta nada, así que deja sin hacer todo lo que en el menú pide confirmación: quitar apps, borrar
temporales, Recall, la IA local, las apps en segundo plano y, en Windows Home, el Sensor de almacenamiento. Si la Protección del
sistema está apagada, la enciende para poder crear el punto de restauración; si aun así no lo consigue, no cambia nada.

Código de salida: `0` todo bien, `1` no se ha hecho, `2` opción desconocida, `3` hecho, pero algo no se ha podido cambiar,
`4` `--revisar` ha encontrado cambios y siguen sin reponer.

## Código abierto

El programa tiene [licencia MIT](LICENSE): puedes usarlo, copiarlo, cambiarlo y compartirlo, siempre que conserves el aviso
de la licencia. Se ofrece sin garantía.

El `.exe` no lo sube nadie a mano: lo compila y lo publica GitHub Actions a partir de este mismo código, y cada compilación
queda a la vista en la pestaña [Actions](https://github.com/XefizouL/MiOptimizadorWin11/actions). El programa no se conecta
a Internet ni envía datos.

En cada compilación, GitHub pasa las pruebas automáticas: la mayoría sobre un Windows 11 simulado en memoria. Después
prueba el `.exe` terminado en un Windows 11 de verdad (con procesador ARM), en una máquina que se destruye al acabar.
Recorre el menú, simula, aplica y revierte los dos perfiles y lo que no está en ellos, y comprueba desde fuera dos cosas: que
el Registro, los servicios y las tareas quedan como estaban, y que Configuración, Microsoft Store, Windows Update y la Luz
nocturna siguen funcionando. Si algo falla, no se publica nada.

Puedes hacer esa misma prueba en tu propia máquina virtual con `Pruebas/ProbarEnWindows11.ps1`.

Para compilarlo tú no hace falta instalar nada: haz un *fork* y GitHub Actions lo compila solo.
