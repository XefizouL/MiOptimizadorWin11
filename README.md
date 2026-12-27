# MiOptimizadorWin11

[![Compilación](https://github.com/XefizouL/MiOptimizadorWin11/actions/workflows/build.yml/badge.svg)](https://github.com/XefizouL/MiOptimizadorWin11/actions/workflows/build.yml)

Un programa para Windows 11 que quita publicidad, reduce los datos que Windows envía a Microsoft, ajusta el equipo para
trabajar o jugar y revisa su seguridad. Desde la versión 2.0 tiene ventana, con el aspecto de Windows 11 y tema claro u
oscuro. Es un solo archivo `.exe` en español: no se instala y no necesita nada más.

Antes de cambiar algo te enseña exactamente qué va a tocar en tu equipo, y no cambia nada hasta que pulsas «Aplicar».
Todos los ajustes que cambia se pueden deshacer, y lo que no tiene vuelta atrás (quitar apps o borrar archivos) te lo
avisa antes.

Es gratis y su código está a la vista de todos, con [licencia PolyForm Noncommercial 1.0.0](LICENSE): puedes usarlo,
cambiarlo y compartirlo, pero no venderlo ni usarlo con fines comerciales sin permiso ([más detalles](#licencia)).

## Descargar

### [Descargar la última versión](https://github.com/XefizouL/MiOptimizadorWin11/releases/latest)

1. En esa página, en el apartado **Assets**, pulsa `MiOptimizadorWin11.exe`. Puede bajarlo cualquiera: no hace falta tener
   cuenta de GitHub.
2. Abre el archivo. Windows pedirá permiso de administrador.

Ocupa unos 130 MB porque lleva dentro todo lo que necesita para funcionar.

En **Assets** solo hay dos archivos del programa: `MiOptimizadorWin11.exe` y su huella, `MiOptimizadorWin11.exe.sha256`
(mira [Comprobar la descarga](#comprobar-la-descarga)). Los dos de **Source code** los añade GitHub a todas las versiones:
son el código, y no hacen falta para usarlo. La versión sin ventana, para scripts, no está ahí: mira
[Sin ventana](#sin-ventana).

### Comprobar la descarga

Es opcional, pero así sabes que tu archivo es idéntico al que compiló GitHub. Baja también
`MiOptimizadorWin11.exe.sha256`: contiene la huella del programa, un código que cambia si el archivo cambia. En la carpeta
donde estén los dos, haz clic derecho en un hueco, elige **Abrir en Terminal** y escribe:

```powershell
(Get-FileHash .\MiOptimizadorWin11.exe).Hash -eq (Get-Content .\MiOptimizadorWin11.exe.sha256).Split(' ')[0]
```

Si responde `True`, es el mismo archivo. Si responde `False`, no lo abras: bórralo y descárgalo otra vez.

### Si Windows avisa o lo bloquea

Los programas no llevan firma digital, que es un certificado de pago que identifica al autor. Por eso:

- **SmartScreen** puede mostrar «Windows protegió su PC». Si lo has descargado de aquí, pulsa **Más información** y
  después **Ejecutar de todas formas**.
- **El Control inteligente de aplicaciones** (Smart App Control), si lo tienes activado, puede bloquearlo del todo y no
  deja hacer excepciones. No te recomiendo apagarlo solo por este programa.

## Usarlo

Al abrirlo analiza tu equipo sin cambiar nada. Arriba está el interruptor **Modo simulación**: encendido, ves lo que haría
cada opción y no cambia nada. La primera vez, enciéndelo y prueba así.

A la izquierda están las secciones:

| Sección | Qué hay |
| --- | --- |
| **Inicio** | Un resumen de tu equipo y de su seguridad, y los dos perfiles: **Seguro**, para cualquier PC, y **Gaming**, el Seguro más los ajustes de energía y de juegos |
| **Ajustes** | Cada ajuste por separado: si ya está puesto, qué ganas, qué pierdes y qué toca exactamente en Windows. Elige los que quieras y aplícalos, o deshaz uno solo |
| **Memoria y apps** | Cómo está repartida la RAM, con botones para vaciar parte de ella, y las apps que se abren al encender el equipo: cuánta RAM usa cada una, y apagarlas o volver a encenderlas |
| **Limpieza** | Cuánto ocupa cada cosa que se puede borrar, para que elijas qué limpiar |
| **Medir y revisar** | Medir la RAM, los procesos, el disco y el arranque para comparar antes y después; ver si una actualización de Windows ha cambiado algo; lo que has cambiado; **Revertir todo** |
| **Seguridad** | Revisa la seguridad del equipo y te la explica en verde, amarillo o rojo, según cómo uses el equipo. Solo mira: no cambia nada |
| **Extras** | Solución de parpadeos de pantalla (MPO), volver a instalar desde Microsoft Store una app quitada, e información sobre la Integridad de memoria (VBS) |

Antes de cambiar nada se abre siempre una vista previa con lo que va a tocar, cómo está ahora y cómo quedará. Ahí puedes
quitar lo que no quieras, y lo que tiene algún riesgo te lo explica antes de hacerlo.

El tema claro u oscuro sigue al de Windows. Si lo cambias a mano, lo recuerda para la próxima vez.

## Deshacer los cambios

Antes de cambiar nada, el programa crea un punto de restauración de Windows y guarda cómo estaba cada cosa en
`C:\ProgramData\MiOptimizadorWin11\backup_original.json`. Da igual que muevas o borres el `.exe`: descárgalo otra vez,
pulsa **Revertir todo** en **Medir y revisar** y todo vuelve a su sitio. Si solo te molesta un ajuste, pulsa su botón
**Deshacer**.

Si Windows no deja crear el punto de restauración, el programa mira por qué, sin cambiar nada, y te lo dice: la
Protección del sistema apagada en el disco donde está instalado Windows (da igual en qué disco tengas el programa), un
servicio que hace falta deshabilitado (Instantáneas de volumen, el proveedor de instantáneas o el sistema de eventos COM+)
o una directiva que lo impide. Te deja abrir la ventana de Windows que lo arregla, volver a intentarlo o seguir solo con la
copia de `backup_original.json`, que sirve para **Revertir todo** pero no sustituye a un punto de restauración. Solo
enciende la Protección del sistema si se lo pides; los servicios y las directivas no los toca.

La ventana y la versión sin ventana usan esa misma copia: lo que hagas con una lo puedes deshacer con la otra. Solo puede
estar abierta una de las dos a la vez. La 2.0 entiende también la copia que guardaron las versiones 1.x, así que puedes
deshacer con ella lo que aplicaste antes.

No borres esa carpeta antes de revertir. Ahí está también `optimizador_log.txt`, con todo lo que ha hecho el programa.
Cuando crece mucho (más de 5 MB), pasa a llamarse `optimizador_log.anterior.txt` y el programa empieza uno nuevo. Solo
se guarda un registro anterior: si ya había uno, se sustituye.

**Lo que no puede devolver:** las apps quitadas, los archivos borrados en las limpiezas y las capturas de Recall. El programa
te lo avisa antes de hacer cada una. Las apps se reinstalan desde Microsoft Store (en **Extras**, **Reinstalar desde
Microsoft Store** abre la página de cada una), salvo quizá **Sugerencias** y **Contactos**, porque Microsoft las ha retirado.

## Si una actualización de Windows cambia algo

Algunas actualizaciones vuelven a encender cosas. El programa no se queda vigilando, porque gastaría memoria: cada vez que
lo abres compara tu equipo con lo que aplicaste y te avisa en **Inicio** si algo ha cambiado. El botón **Revisar si Windows
Update cambió algo**, en **Medir y revisar**, te enseña qué es y, si quieres, vuelve a poner solo eso.

## Qué cambia

- **Apps sobrantes, publicidad e IA:** quita Noticias, El Tiempo, Sugerencias, Solitario, Contactos y Centro de
  opiniones. Apaga los anuncios, el Copilot integrado, los Widgets y la búsqueda de Bing en Inicio. Antes de quitar
  apps, Recall o el servicio de IA local, te avisa.
- **Telemetría y segundo plano:** reduce los datos que se envían a Microsoft, impide que Edge se quede trabajando por
  detrás y deja de compartir las actualizaciones descargadas con otros equipos.
- **Arranque y menús:** quita la espera que Windows pone a las apps que se abren al encender y hace que los submenús se
  abran casi al instante.
- **Energía** (solo Gaming): plan de alto rendimiento y programas sin freno. En portátiles avisa de la batería y pide
  confirmación. En los que usan el reposo moderno (S0) no cambia el plan: ofrece el modo **Mejor rendimiento** de Windows,
  y solo con el cargador puesto.
- **Juegos** (solo Gaming): apaga la grabación oculta y activa el Modo Juego y las optimizaciones gráficas.
- **Almacenamiento:** borra los temporales de más de 24 horas, activa el Sensor de almacenamiento solo para temporales (si
  ya lo tenías encendido no lo toca, y respeta cada cuánto lo tuvieras puesto) y deja de anotar cuándo se abrió cada archivo,
  lo que ahorra escrituras en el disco.

Esto no está en los perfiles; solo se hace si lo eliges tú:

- **Apps de inicio** (en **Memoria y apps**): las apaga igual que el Administrador de tareas, sin desinstalarlas. No deja
  apagar tu antivirus, nada de Windows ni los programas del fabricante de tu sonido, tu gráfica, tu teclado o tu ratón. Ojo:
  si el teclado o el ratón usan el controlador genérico de Windows, no puede saber de quién son.
- **SysMain y Prefetch** (en **Ajustes**): pueden ayudar con un disco lento o poca RAM. En un SSD rápido no suelen acelerar
  nada, y tus apps pueden tardar algo más en abrirse. Con SysMain apagado, Windows tampoco comprime la memoria.
- **Multimedia** (en **Ajustes**): dos valores de MMCSS, el servicio de Windows que da prioridad al sonido y al vídeo para
  que no se corten. Siempre ves el valor que tienes ahora, en decimal y en hexadecimal.
  - `SystemResponsiveness` es la parte del procesador que Windows guarda para los demás programas: 20 (`0x14`) es lo normal,
    y 10 (`0x0A`) deja algo más de margen al sonido, al vídeo y a algunos juegos. Nunca ofrece 0: muchas guías lo
    recomiendan, pero Windows no acepta menos de 10 y lo trata como 20.
  - `NetworkThrottlingIndex` es el freno de red mientras suena algo: 10 (`0x0A`) es lo normal y `0xFFFFFFFF` lo quita. Sin
    freno solo se nota al descargar mucho mientras suena audio o vídeo. No baja el ping y, con la red muy cargada, el
    sonido puede dar pequeños cortes.
  - El botón **Aplicar configuración Multimedia** pone las dos cosas a la vez: 20 y sin freno. Todo se nota al reiniciar.
- **Memoria RAM** (en **Memoria y apps**): vacía a mano la memoria en espera (lo que Windows guarda por si vuelves a abrir
  algo), la que espera para escribirse en el disco o la de los programas abiertos, como la herramienta RAMMap de Microsoft.
  Windows ya libera esa memoria solo cuando un juego o un programa la necesita, y se vuelve a llenar poco a poco: úsalo
  solo si notas el equipo cargado. Nunca lo hace por su cuenta ni se queda vigilando.
- **Limpieza** (en **Limpieza**): temporales de más de 24 horas, descargas de Windows Update, caché de Optimización de
  distribución, caché de gráficos de DirectX y versiones antiguas de las piezas de Windows.

**Lo que nunca apaga ni quita:** Microsoft Defender, SmartScreen, Windows Update, Microsoft Store, Xbox y el archivo de
paginación. Tampoco toca los servicios `CDPSvc` y `CDPUserSvc` ni la configuración de arranque (`bcdedit`). La única
excepción es una pausa: si aceptas borrar las descargas de Windows Update, lo para mientras borra y lo deja como estaba.

## Revisión de seguridad

La sección **Seguridad** revisa más de 40 puntos sin cambiar nada. Antes te hace tres preguntas:

- si el equipo es de escritorio o portátil (te propone la respuesta según tenga batería o no);
- para qué lo usas: trabajo o estudio, uso diario, o juegos con antitrampas;
- si usas carpetas compartidas, un NAS o impresoras antiguas en tu red.

Con tus respuestas ordena los avisos. En un portátil pesan más el cifrado del disco y las redes públicas. Con juegos añade
la compatibilidad con los antitrampas. Y si usas un NAS, lo que esos aparatos necesitan sale como información, no como
riesgo. Las respuestas se guardan en `preferencias.json`, aparte del respaldo: «Revertir todo» no las toca.

Lo que mira:

- **Antivirus:** Microsoft Defender (o el antivirus que tengas): la protección en tiempo real, la fecha de sus
  definiciones, la protección contra alteraciones, la protección en la nube, la de aplicaciones no deseadas, el Acceso
  controlado a carpetas y las reglas de reducción de la superficie de ataque (ASR). También sus exclusiones: las tan
  amplias como `C:\`, Descargas, la carpeta temporal o todos los `.exe` salen en rojo.
- **Protecciones de Windows:** el Firewall en cada tipo de red, SmartScreen, el Control inteligente de aplicaciones, el
  Control de cuentas de usuario y la Protección de administrador.
- **Arranque y núcleo:** la Integridad de memoria, el Arranque seguro, el TPM 2.0, BitLocker, la protección de LSA,
  Credential Guard, la lista de controladores vulnerables de Microsoft, la protección DMA, y si el disco es GPT y el
  arranque UEFI. Si el disco está cifrado, te recuerda que guardes la clave de recuperación fuera del PC.
- **Red:** SMBv1, que sale en rojo si está encendido; la firma SMB; el Escritorio remoto; LLMNR, NetBIOS, WPAD y mDNS;
  WinRM, OpenSSH, el Registro remoto e IIS; los programas que esperan conexiones desde fuera de tu equipo; el archivo
  `hosts`, y los servidores DNS de cada conexión.
- **Cuentas:** quién es administrador, si la cuenta de invitado está activada, si Windows entra solo sin pedir contraseña,
  NTLMv1 y TLS.
- **Programas que se esconden:** suscripciones de WMI, programas desviados (IFEO), servicios con la ruta sin comillas,
  tareas programadas raras y trabajos de BITS.
- **Los últimos 30 días:** si alguien ha borrado los registros de eventos, si ha habido cambios importantes en Defender y
  si se ha apagado el Firewall.
- **Actualizaciones:** cuántos días hace de la última y si falta reiniciar.
- **Programas de inicio** que se abren desde una carpeta temporal o no llevan firma digital.

Si lo usas para jugar, añade la **compatibilidad con los antitrampas** (Vanguard, FACEIT, Javelin, Ricochet y los torneos
de Fortnite). Es una tabla con lo que suelen pedir: TPM 2.0, Arranque seguro, UEFI y GPT, protección DMA e Integridad de
memoria. Te recuerda que guardes la clave de BitLocker antes de entrar en la BIOS. Y te avisa de que no pongas las reglas
ASR ni el Acceso controlado a carpetas directamente en modo bloqueo: pruébalos antes en modo auditoría, para que no
bloqueen tus partidas guardadas o los lanzadores de juegos.

Cada punto sale en verde, amarillo, rojo o como información, con una explicación sencilla y, si hace falta, un botón que
abre la pantalla de Windows donde se cambia. Lo que no se puede leer, por permisos o porque esa edición de Windows no lo
tiene, sale como «sin datos», nunca como un fallo. Nada depende del idioma de Windows.

El informe se puede guardar en `.txt` o `.md`. La casilla **Ocultar nombre de equipo y usuario** viene marcada: así cambia
el nombre del equipo, el de las cuentas y los correos por marcas como `[EQUIPO]` y `[USUARIO]`, y tu carpeta personal sale
como `%USERPROFILE%`. Nunca lleva contraseñas: de la que Windows puede guardar para entrar solo, mira únicamente si existe.

## Avisos importantes

- **Widgets y búsqueda:** las versiones recientes de Windows protegen los Widgets con un controlador llamado UCPD y no dejan
  que otros programas los apaguen. El programa lo comprueba, te lo dice y sigue con lo demás. Apágalos tú en
  **Configuración > Personalización > Barra de tareas**. En algunas versiones pasa también con las imágenes del buscador:
  verás el motivo en rojo y el resto seguirá funcionando.
- **Logros de Xbox:** al apagar el servicio de telemetría `DiagTrack`, algunos juegos de Xbox para PC pueden dejar de
  anotar logros. Si juegas a ellos, deshaz ese ajuste.
- **Próxima versión de Windows:** una de las tareas de telemetría comprueba si tu equipo puede recibirla. Sin ella,
  Windows Update podría tardar en ofrecértela. Las actualizaciones de seguridad siguen llegando.
- **No esperes milagros:** en un PC moderno, la mayoría de estos ajustes dan más tranquilidad que velocidad.

## Sin ventana

`MiOptimizadorWin11-CLI.exe` es el mismo programa con el menú de texto de las versiones 1.x y con órdenes para scripts. No
está en la página de descargas, que solo lleva la ventana, pero GitHub la compila y la prueba con cada cambio, igual que la
ventana. Para bajarla, entra con una cuenta de GitHub en la pestaña
[Actions](https://github.com/XefizouL/MiOptimizadorWin11/actions/workflows/build.yml), abre la última compilación de `main`
que haya salido en verde y, abajo, en **Artifacts**, descarga `MiOptimizadorWin11-CLI`: es un `.zip` con el programa
dentro. GitHub borra esos archivos a los 90 días; si ya no está, haz un *fork* del repositorio y GitHub Actions la compilará
en el tuyo.

Su menú:

| Opción | Qué hace |
| --- | --- |
| `1` | Perfil **Seguro**, para cualquier PC |
| `2` | Perfil **Gaming**: el Seguro más los ajustes de energía y de juegos |
| `M1` a `M6` | Solo un módulo |
| `M7` | Apps que se abren solas al encender: cuánta RAM usa cada una, y apagarlas o volver a encenderlas |
| `O` | Ajustes de riesgo, SysMain y Prefetch. No están en ningún perfil |
| `O3` y `O4` | Multimedia: la reserva de procesador (`SystemResponsiveness`) y el freno de red (`NetworkThrottlingIndex`) |
| `L` | Limpieza profunda del disco. Te dice cuánto ocupa cada cosa antes de preguntarte |
| `P` | Solución de parpadeos de pantalla (MPO) |
| `V` | Explica la Integridad de memoria (VBS); no la cambia |
| `C` | Mide la RAM, los procesos, el disco y el arranque, para comparar antes y después |
| `U` | Busca lo que una actualización de Windows haya vuelto a encender y te ofrece apagarlo otra vez |
| `A` | Revisa la seguridad del equipo. Solo mira |
| `H` | Deshace **un solo** ajuste |
| `R` | **Revierte** todo al estado original |
| `T` | Abre Microsoft Store para volver a instalar una app quitada |
| `D` | Analiza el equipo otra vez |
| `S` | Enciende la **simulación**: ves lo que haría sin que cambie nada |

`O3`, `O4` y `A` son de la versión 2.0. Vaciar la memoria RAM solo se puede hacer desde la ventana.

Para automatizar o hacer pruebas tiene también estas órdenes. Abre antes la consola como administrador.

| Orden | Qué hace |
| --- | --- |
| `MiOptimizadorWin11-CLI.exe --estado` | Enseña el equipo y cómo está cada ajuste. No cambia nada |
| `MiOptimizadorWin11-CLI.exe --auditar` | Revisa la seguridad del equipo y la explica. No cambia nada. Antes se llamaba `--seguridad`, que sigue valiendo |
| `MiOptimizadorWin11-CLI.exe --auditar --anonimo --guardar informe.md` | Lo mismo, sin el nombre del equipo ni el de las cuentas, y además lo guarda en un archivo (`.md` o `.txt`). Sin `--anonimo`, el archivo lleva los nombres |
| `MiOptimizadorWin11-CLI.exe --simular` | Enseña lo que haría el perfil Seguro. No cambia nada |
| `MiOptimizadorWin11-CLI.exe --aplicar-seguro` | Aplica el perfil Seguro |
| `MiOptimizadorWin11-CLI.exe --revisar` | Enseña qué ajustes ya no están como los dejaste y pregunta si los vuelve a poner |
| `MiOptimizadorWin11-CLI.exe --revertir` | Devuelve todo al estado original |
| `MiOptimizadorWin11-CLI.exe --licencias` | Enseña las licencias de las piezas de otros que lleva el programa |

Las cuatro primeras solo escriben en `optimizador_log.txt`, el registro de actividad del programa, y con `--guardar`, el
informe que le pidas. `--revisar` es la única que
espera tu respuesta. Para usarla en un script sin que pregunte: `cmd /c "MiOptimizadorWin11-CLI.exe --revisar < NUL"`. En
una tarea programada, pon además la carpeta del programa en **Iniciar en** y marca **Ejecutar con los privilegios más
altos**.

`--aplicar-seguro` no pregunta nada, así que deja sin hacer todo lo que en el menú pide confirmación: quitar apps, borrar
temporales, Recall, la IA local, las apps en segundo plano y, en Windows Home, el Sensor de almacenamiento. Si no puede
crear el punto de restauración, dice por qué. Si lo único que falta es la Protección del sistema en el disco de Windows, la
enciende y lo vuelve a intentar; si es otra cosa (un servicio deshabilitado o una directiva) o aun así no lo consigue, no
cambia nada.

Código de salida: `0` todo bien, `1` no se ha hecho, `2` opción desconocida, `3` hecho, pero algo no se ha podido cambiar,
`4` `--revisar` ha encontrado cambios y siguen sin reponer. `--auditar` termina con `0` aunque encuentre riesgos: los
explica en pantalla.

La ventana no entiende estas órdenes: si se las pones, te dice que uses `MiOptimizadorWin11-CLI.exe`.

## Licencia

Desde la versión 2.1.2, el programa tiene la licencia [PolyForm Noncommercial 1.0.0](LICENSE). Su código sigue siendo
público y gratuito, pero ya no es «código abierto» en sentido estricto: es *source-available*, es decir, código a la vista
de todos, con condiciones. En pocas palabras:

- **Sí puedes**, gratis y sin pedir permiso, usarlo para fines no comerciales: en tu PC, para estudiar, por afición o para
  probarlo. También puedes leer y cambiar el código, y compartirlo, cambiado o no. Pueden usarlo, además, colegios,
  universidades, ONG y organismos públicos.
- **No puedes**, sin permiso previo del autor, venderlo ni usarlo con fines comerciales: por ejemplo, cobrar por él,
  meterlo en un producto o servicio de pago, usarlo en un negocio para optimizar equipos de clientes o usarlo en una
  empresa para su negocio.
- **Si lo compartes**, tiene que ir con la licencia, o con su enlace, y con esta línea:
  `Required Notice: Copyright 2026 XefizouL (https://github.com/XefizouL/MiOptimizadorWin11)`
- Se ofrece **sin garantía**, tal cual.

Si quieres usarlo con fines comerciales, pide permiso al autor, [XefizouL](https://github.com/XefizouL), por ejemplo
abriendo un *issue* en este repositorio. Este resumen solo ayuda a entenderla: lo que vale es el texto de la licencia, en
inglés, que está en [LICENSE](LICENSE).

**Las versiones anteriores conservan su licencia.** De la `v1.0.0` a la `v2.1.1` se publicaron con licencia MIT, y para
ellas sigue valiendo: quien tenga una puede seguir usándola según la MIT. La licencia nueva vale para el código desde este
cambio y para las versiones siguientes.

**Las piezas de otros conservan su propia licencia**, la MIT: la ventana usa [WPF-UI](https://github.com/lepoco/wpfui), y
los dos programas, .NET de Microsoft. Sus avisos están en [LICENCIAS-DE-TERCEROS.md](LICENCIAS-DE-TERCEROS.md) y dentro
del propio programa: botón **Licencias** en la ventana, u orden `--licencias`.

Los `.exe` no los sube nadie a mano: los compila y los publica GitHub Actions a partir de este mismo código, y cada
compilación queda a la vista en la pestaña [Actions](https://github.com/XefizouL/MiOptimizadorWin11/actions). El programa no
se conecta a Internet ni envía datos.

En cada compilación, GitHub pasa más de 500 pruebas automáticas, la mayoría sobre un Windows 11 simulado en memoria. Abre
además la ventana en un Windows Server y recorre sus siete secciones con la simulación encendida, haciendo capturas.
Después prueba los dos `.exe` terminados en un Windows 11 de verdad (con procesador ARM), en una máquina que se destruye al
acabar. Recorre el menú, simula, aplica y revierte los dos perfiles y lo que no está en ellos, incluidos los dos valores de
Multimedia. También le quita lo que necesita el punto de restauración (un servicio y la Protección del sistema), para
comprobar que dice por qué no puede crearlo y que no cambia nada. Comprueba desde fuera dos cosas: que el Registro, los
servicios y las tareas quedan como estaban, y que Configuración, Microsoft Store, Windows Update y la Luz nocturna siguen
funcionando. Pasa también la revisión de seguridad y comprueba que no cambia nada: ni el Registro, ni los servicios, ni
las tareas, ni WMI, ni los archivos que lee. Si algo falla, no se publica nada.

Puedes hacer esa misma prueba en tu propia máquina virtual con `tests/ProbarEnWindows11.ps1`; con `-Gui` prueba también la
ventana.

Para compilarlo tú no hace falta instalar nada: haz un *fork* y GitHub Actions lo compila solo.
