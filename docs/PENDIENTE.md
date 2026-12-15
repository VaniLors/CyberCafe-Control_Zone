# Estado / pendiente (2026-12-14, v1.1.1 definitiva)

## Errores reportados por Lumy

1. **Audio de alarma en otra PC** — resuelto el 2026-11-23.
   - Causa: el audio y la base viven en `C:\ProgramData\CyberCafe`, no junto al `.exe`.
   - Además, los MP3 dependen del codec MPEG de Windows; en ediciones N o PCs de prueba sin *Media Feature Pack* no abren.
   - Cambios: `Probar sonido` muestra el error real, el aviso de alarma muestra el motivo, se valida que el WAV/MP3 sea real y se recomienda WAV.
   - Falta: validar en la PC de prueba con un WAV (**Ajustes → Alarma → Elegir audio → Probar sonido → Guardar audio**).

2. **Cerrar con la X dejaba el icono y al reabrir se cerraba solo** — resuelto el 2026-11-24.
   - Causa: `MainWindow` llamaba a `_viewModel.Dispose()` en `Closing`, aunque ese cierre se cancelaba para ocultar la ventana a la bandeja. El `Dispose` liberaba `_refreshGate` y paraba el temporizador. Al reabrir desde el icono, `Opened` volvía a inicializar y `WaitAsync()` sobre el `SemaphoreSlim` ya liberado lanzaba `ObjectDisposedException` en un `async void`, cerrando la aplicación.
   - Fix: el `Dispose` del ViewModel pasó al evento `Closed` (solo cierre real). `RefreshSnapshotAsync` e `InitializeAsync` se ignoran si el ViewModel ya está liberado.
   - Efecto: la X sigue ocultando a la bandeja; el icono reabre la misma ventana con los datos vivos; turnos, agentes y alarmas siguen activos mientras está oculta.
   - Además, la central recuerda el último perfil en `central.session.json` (`DesktopSessionStore`) y lo restaura al reabrir, sin pedir clave otra vez. **Cerrar sesión** sí borra el archivo; salir desde la bandeja no.

3. **No se podía cerrar el turno con sesiones activas** — resuelto el 2026-11-27.
   - Antes, `CloseShiftAsync` rechazaba el cierre si había sesiones activas del turno («Finalízalas antes de cerrar caja»).
   - Ahora el cierre avisa cuántas sesiones siguen activas y las deja vivas. Al abrir el siguiente turno, `OpenShiftAsync` traspasa esas sesiones (libres o prepagas) al nuevo turno y a la persona que lo abre, guardando en `Notes` quién las inició y añadiendo una auditoría `sesion-traspasada`.
   - Contabilidad: el prepago cobrado al iniciar sigue en el turno anterior; el total de la sesión libre o el extra del prepago se cobra en el turno que relevó.

4. **«+ Otro servicio» fuera de Caja y turnos; PDF por módulo** — resuelto el 2026-11-27.
   - El botón `+ Otro servicio` desapareció de Caja y turnos y pasó al nuevo módulo **Otros servicios**, ubicado debajo de Consolas en la navegación. El módulo muestra hora, concepto, detalle y monto de cada cobro suelto del turno, total y sus botones **+ Otro servicio** y **Generar PDF**.
   - Los cuatro módulos (PC, Billar, Consolas y Otros servicios) tienen **Generar PDF**. Cada PDF es A4 con el historial **solo de ese módulo** del turno abierto; Caja y turnos mantiene su PDF del historial completo.
   - Las ventas manuales llegan al detalle como `Kind = "Otro servicio"` y `ShiftActivityView` expone `ResourceType`/`SessionId` opcionales para filtrar sin mezclar módulos.
   - Lumy pidió **no generar más ZIP**: el cierre fue directamente con el instalador Inno Setup (`scripts\compilar-instalador.ps1` → `instalador\CyberCafe-Control v1.0.1.exe`).

5. **PDF de Caja más claro y casillas de Productos por stock** — resuelto el 2026-11-27.
   - El PDF general de Caja y turnos ahora muestra **hora de entrada y hora de salida**, un resumen sencillo y una sección **HISTORIAL DEL TURNO** con lo que pidieron o compraron **en orden descendente**. Se quitó la lista técnica de movimientos de ese historial; los títulos de ventas de productos muestran el producto (`2× Cerveza`).
   - En Productos se eliminó el botón **+** global: ahora hay **una casilla «Vendí» por unidad anotada** (`Stock + ventas vivas del turno`). Así, 5 galletas generan 5 casillas; vender una no las encoge. Al agotarse, la fila muestra **«Agotado: producto»** y el aviso lo confirma. Sin stock definido se mantienen 15 casillas.

6. **Recursos incluidos y alarma lista** — resuelto el 2026-11-27.
   - Se copiaron al repositorio, dentro de `CyberCafe.Data/Assets` y como recursos incrustados en el `.dll`, el logo `Logo_Zona-Gamer.png`, el QR `Qr_cobro_Banco_Fie (2).png` y el MP3 `The Verve - Bitter Sweet Symphony [1lyu1KKwC74].mp3`.
   - `DefaultAssetSeeder` deja configurados logo, QR de cobro y canción de la alarma en `C:\ProgramData\CyberCafe` (o `~/.local/share/CyberCafe`). El QR y la canción se copian una sola vez; el logo se repone siempre.
   - El agente ya trae `fondobloq.jpg` y el icono `zona-gamer.ico` incluidos; nada se copia a mano.
   - Si el MP3 falla por codec MPEG, `AlarmPlayer` usa automáticamente el timbre WAV de respaldo y avisa en pantalla. En **Ajustes → Alarma** se puede probar, guardar y cambiar la canción cuando se quiera.

7. **Logo fijo y nombre del instalador** — resuelto el 2026-11-27.
   - Se quitó la pestaña **Marca** de Ajustes y sus comandos de elegir/quitar/guardar logo. El logo `Logo_Zona-Gamer.png` queda fijo en central y cliente.
   - El agente lleva el mismo PNG como `EmbeddedResource`; si no hay caché o la central no responde, usa ese recurso y nunca dibuja el monograma **CC**. Tampoco vuelve a CC al cambiar la configuración del agente.
   - El instalador se llama `CyberCafe-Control v1.0.1.exe` y el nombre mostrado al instalar es `CyberCafe-Control` versión `1.0.1`. Se borró `CyberCafe-Setup.exe`.
   - El arranque sigue en `commonstartup` para todos los usuarios. No se puede garantizar que un administrador de Windows no lo desactive; se documentó la limitación en `docs/ESTADO.md` y `docs/PROTECCION_CLIENTES.md`.

8. **Múltiples instancias de la central** — corregido en el código el 2026-11-28, **desplegado en v1.0.1 el 2026-11-29**.
   - Lumy abrió la central y otra persona la abrió otra vez; aparecía una ventana nueva sin los perfiles de la sesión ya iniciada, solo con la contraseña.
   - Causa: cada proceso creaba su propio `AppServices`, bandeja y `LoginWindow`, sin saber que ya existía otra central.
   - Fix: `Program.Main` toma un mutex global de Windows antes de crear la aplicación. Si ya hay una central, la segunda apertura avisa mediante un evento global, muestra/activa la ventana existente y termina sin crear servicios, bandeja ni ventanas.
   - La señal se atiende en el hilo de la interfaz con `ShowMainWindow()`, la misma ruta del icono de bandeja. Si la ventana estaba oculta, reaparece con la sesión, perfiles y turno de la instancia original.
   - El guard es de equipo (`Global`), no de usuario ni de sesión, así que también funciona si abre otra persona con otro usuario de Windows. El agente no se tocó: cada usuario de la PC necesita su propio proceso.
   - En Linux/macOS se mantiene el comportamiento anterior para no dejar ventanas atrapadas.
   - Desplegado en v1.0.1 el 2026-11-29 con la orden de Lumy: se regeneró el instalador, se cambió la versión y se dejó el `.exe` en Documentos.

9. **Icono del programa con el logo Zona Gamer** — corregido en el código el 2026-11-29, **desplegado en v1.0.1 el 2026-11-29**.
   - Lumy pidió que `Logo_Zona-Gamer.png` sea el icono de la app, visible al ejecutarla y al fijarla en la barra de tareas.
   - El PNG se convirtió a `Assets\zona-gamer.ico` con tamaños 16, 24, 32, 48, 64, 128 y 256 px, con el logo centrado y fondo transparente. Ese mismo archivo se usa en central y agente.
   - Los `.csproj` llevan `<ApplicationIcon>`, así que el icono queda incrustado en los `.exe` (barra de tareas, Administrador de tareas y propiedades del archivo).
   - `App.axaml` aplica el icono a todas las ventanas desde el estilo global de `Window`, incluidos los diálogos; la bandeja sigue usando el mismo `.ico`.
   - `instalar.iss` añade `IconFilename` a los cuatro accesos (Menú Inicio e Inicio), para que el icono del logo se vea también en los accesos directos.
   - Desplegado en v1.0.1 el 2026-11-29 con la orden de Lumy: se regeneró el instalador, se cambió la versión y se dejó el `.exe` en Documentos.

10. **Error `MciSendString` al reproducir la alarma** — corregido en el código el 2026-11-29, **desplegado en v1.0.1 el 2026-11-29**.
    - Lumy capturó: `Unable to find an entry point named 'MciSendString' in DLL 'winmm.dll'. Se usa el timbre de respaldo.`
    - Causa: la función exportada por `winmm.dll` se llama **`mciSendStringW`** (eme minúscula). El `DllImport` dejaba que .NET añadiera la `W` al nombre C# `MciSendString`, buscaba `MciSendStringW` y Windows no la encontraba. Por eso siempre caía al WAV de respaldo, aunque el MP3 fuera válido.
    - Fix: `DllImport` con `EntryPoint = "mciSendStringW"` y `ExactSpelling = true`. `PlaySound` también quedó fijado a `PlaySoundW` para evitar el mismo problema de mayúsculas.
    - El timbre de respaldo sigue activo para los casos reales de falta de codec MPEG (ediciones N o PCs sin *Media Feature Pack*) y para cualquier otro fallo de audio.
    - Se añadieron dos pruebas que verifican los `EntryPoint` exactos, para que el error no vuelva a aparecer.
    - Se validaron los 4 MP3 de `Descargas` antes de descartarlos: todos `mp3`, 48 kHz, estéreo, de 2.5 a 4.4 MB y decodifican completos. El fallo era del entry point, no del archivo.
    - Desplegado en v1.0.1 el 2026-11-29 con la orden de Lumy: se regeneró el instalador, se cambió la versión y se dejó el `.exe` en Documentos.

11. **Monitoreo de pantalla del agente** — agregado en el código el 2026-11-29, **desplegado en v1.0.1 el 2026-11-29**.
    - Lumy pidió que, al abrir una PC desde el módulo de PCs, pueda verse qué está haciendo el cliente en la pantalla y dejar constancia de actividades a revisar.
    - Nuevo comando `StartMonitoring`/`StopMonitoring` de la central al agente. El agente captura el escritorio con GDI + SkiaSharp cada 2 segundos y envía un PNG por HTTP a `/agent-screen/frame`, autenticado con la clave de agente.
    - Las imágenes viven solo en memoria (`ScreenMonitorService`); no se guardan en disco ni viajan dentro de SignalR. Al cerrar la ventana de monitoreo, bloquear la PC, reiniciar, apagar o suspender, el agente deja de capturar.
    - En la ventana **Ver pantalla** se muestran la imagen en vivo, la hora del último fotograma, la aplicación en primer plano y un botón **Marcar actividad**. Si aparece un proceso a revisar (Administrador de tareas, CMD, PowerShell, regedit, etc.) se escribe una auditoría `actividad-a-revisar` una sola vez por cambio de proceso.
    - El aviso es para revisión humana: no bloquea la PC ni intenta ocultar lo que hace el cliente.
    - Desplegado en v1.0.1 el 2026-11-29 con la orden de Lumy: se regeneró el instalador, se cambió la versión y se dejó el `.exe` en Documentos.

12. **Cambiar de PC, billar o consola sin perder el tiempo** — agregado en el código el 2026-11-29, **desplegado en v1.0.1 el 2026-11-29**.
    - Lumy pidió mover la sesión cuando el cliente cambia de máquina por comodidad u otro motivo: PC-01 a PC-12, de un billar a otro o de una consola a otra.
    - Al abrir una máquina con sesión activa aparece el botón del módulo: **Cambiar PC** en PCs, **Cambiar billar** en Billar y **Cambiar consola** en Consolas. Cada botón solo ofrece destinos de su mismo módulo, libres y (en PCs) con agente conectado.
    - `MoveSessionAsync` cambia `ResourceId` dentro del mismo bloqueo de la central, conserva inicio, fin previsto, minutos, prepago y tarifa congelada. No crea una venta nueva: el cobro final sigue siendo el de la sesión original.
    - En PCs, la máquina de origen recibe `Lock` y el destino recibe `StartSession` con el mismo `SessionId` y el tiempo ya calculado; se registra una auditoría `sesion-movida` con el origen y el destino.
    - Se rechaza mover a una máquina ocupada, desactivada, de otro módulo o sin agente en el caso de PCs.
    - Desplegado en v1.0.1 el 2026-11-29 con la orden de Lumy: se regeneró el instalador, se cambió la versión y se dejó el `.exe` en Documentos.

13. **SQLite Error 8 al cerrar el turno como dueño** — mitigado en el código el 2026-11-29, **desplegado en v1.0.1 el 2026-11-29**.
    - Lumy reportó: `No se pudo cerrar el turno: SQLite Error 8: 'attempt to write a readonly database'.` después de 5 horas de uso normal.
    - El perfil de dueño solo cambia la autorización; no cambia la conexión ni abre la base en modo lectura. El repo no usa `Mode=ReadOnly`, WAL ni `query_only`: el error viene de fuera (Windows u otro proceso).
    - Causas probables: el archivo o la carpeta `C:\ProgramData\CyberCafe` quedaron con atributo/ACL de solo lectura (por ejemplo, la base la creó un Administrador y después la abrió un usuario estándar), o un antivirus, Copia Segura / OneDrive o una restauración reemplazó `cybercafe.db` mientras la central seguía abierta y con conexiones en pool.
    - Fix en código: `CloseShiftAsync` detecta el error aunque venga envuelto en `DbUpdateException` (EF Core lo oculta como `InnerException`) y lo convierte en un `OperationResult.Fail` con mensaje claro, la ruta exacta, el estado revisado (atributo y carpeta escribible) y pasos concretos. Antes se mostraba el texto crudo de SQLite. El detalle técnico sigue yendo al log de `C:\ProgramData\CyberCafe\logs`.
    - El turno **no queda cerrado a medias**: `SaveChangesAsync` es una sola transacción y falla antes de marcar el cierre; no se pierde ninguna venta. Solo hay que corregir permisos y repetir el cierre.
    - `scripts/instalar.iss` ahora crea `%ProgramData%\CyberCafe` con permiso `users-modify` y aplica `icacls` también en actualizaciones; se instala además el script `Reparar permisos.ps1`.
    - Para una PC ya instalada con v1.0.0 o anterior: cerrar la central, ejecutar como Administrador `Reparar permisos.ps1` (o `scripts/reparar-permisos.ps1` desde el repo) y volver a abrir. El script solo quita el atributo de solo lectura a los archivos de la base y da permiso de escritura a Users; no toca datos ni reportes.
    - Desplegado en v1.0.1 el 2026-11-29 con la orden de Lumy: se regeneró el instalador, se cambió la versión y se dejó el `.exe` en Documentos.

## `CashView.axaml`

- El error que vio Lumy era en realidad la copia vieja (`2.txt`) que VS Code sobrescribió en disco el 23:36: tenía un `2` suelto, `FontWight` y `{Binding TotalSalesText}` (inexistente).
- Restaurado desde `1.txt` / respaldo de las 23:07. Ya compila sin errores ni advertencias.
- Si vuelve el aviso de VS Code: **Comparar → Revertir archivo**, nunca «Sobreescribir».

## Publicación / GitHub

- Repo creado y publicado por el agente: `https://github.com/VaniLors/CyberCafe-Control_Zone`, rama `main`, commit inicial `bb04b07`. Lumy pidió subir también estos últimos ajustes visuales.
- ZIP nuevo generado el 2026-11-24: `/home/vanilors/Descargas/CyberCafe-Beta-0.9.1-Windows.zip` (81 MB: `central\`, `agente\` y `LEEME.txt`). Reemplaza al 0.9.0, que quedó desactualizado.
- Release `v0.9.1` publicado con ese ZIP adjunto: https://github.com/VaniLors/CyberCafe-Control_Zone/releases/tag/v0.9.1
- El instalador final se compila **self-contained**: incluye el runtime .NET 10, así que no hay que instalarlo a mano en ninguna PC. Lumy pidió el `.exe` en `Documentos`, sin ZIPs.
- `dist/` y `.vscode/` están en `.gitignore`: el autoguardado que activé es solo local y **no** se sube al repo (corrección a lo dicho el 23/11).
- **Descargas en GitHub**: el README tiene una tabla con un botón por versión. La **1.1.1** es la definitiva; los instaladores anteriores siguen adjuntos a sus releases y la beta 0.9.1 conserva su ZIP portable. El repositorio es público, así que se descargan sin iniciar sesión.

## Entrega final (2026-12-14, v1.1.1 definitiva)

- `CyberCafe-Control v1.1.1.exe` generado con Inno Setup 6.7.4 y `-SelfContained`.
- Ubicación final: `/home/vanilors/Documentos/CyberCafe-Control v1.1.1.exe`.
- Copia local (no versionada): `instalador/CyberCafe-Control v1.1.1.exe`.
- Tamaño: `121197961` bytes.
- SHA256: `845995610fb5106c1d595146b51f479502cd31e2818742c7ec1727c18adef568`.
- Cambios incluidos:
  - **No cerrar sesión con turno abierto**: si el perfil actual tiene su turno de caja
    abierto, «Cerrar sesión» muestra un aviso y no cierra. Primero hay que cerrar el
    turno en «Caja y turnos».
  - **El dueño salta la ventana de Caja Inicial y productos**: al iniciar sesión, su
    turno se abre directo con Caja Inicial en 0 y sin conteo de productos. Lo mismo si
    abre el turno desde la cabecera o desde Caja. Los demás perfiles siguen viendo la
    ventana.
  - **Cantidades editables para el personal**: en la ventana de apertura, cada producto
    tiene su cantidad editable con botones − y +, selección automática al tocar el campo
    y lectura directa de lo escrito al pulsar «Continuar». Una casilla vacía cuenta
    como 0.
  - **La cantidad contada queda como Cantidad real**: al abrir el turno, el número que
    puso el empleado actualiza el stock del producto en «Productos», tanto si lo baja
    como si lo sube, incluso si lo deja en 0. Los productos que no se contaron conservan
    su cantidad.
  - **Al cerrar el turno, los productos vuelven al número del dueño**: el stock se
    restablece a la cantidad predeterminada configurada por el dueño en Productos.
  - **Iconos sin cambios**: central, agente e instalador conservan el icono actual.
- Build: `dotnet build CyberCafe.slnx` → 0 errores, 0 advertencias.
- Tests: `dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj` → 95/95.
- GitHub: release `v1.1.1` con su instalador, marcada como última y definitiva;
  README con tabla de descargas actualizada.
- Esta es la entrega definitiva: no se harán más cambios.
- Los cambios de esta entrega se suben a `main` en el commit final de este cierre.

## Entrega final (2026-12-03, v1.0.4)

- `CyberCafe-Control v1.0.4.exe` generado con Inno Setup 6.7.4 y `-SelfContained`.
- Ubicación final: `/home/vanilors/Documentos/CyberCafe-Control v1.0.4.exe`.
- Copia local (no versionada): `instalador/CyberCafe-Control v1.0.4.exe`.
- Tamaño: `121129661` bytes.
- SHA256: `eac283f4fc77ce5f48f69e55cd734b880808caa8809aa47a2002f16425f1960e`.
- Cambios incluidos:
  - **Cancelar sesión** también en prepago, desde cualquier perfil, durante los
    primeros 5 minutos (PC, Billar y Consolas).
  - **Cantidad de productos** editable por el dueño; al guardar queda como stock y se
    regeneran las casillas «Vendí». El personal puede omitir el conteo.
  - **Una sola instancia del agente**: abrir el agente varias veces ya no crea procesos
    ni ventanas nuevas; la primera instancia trae su ventana al frente.
- Build: `dotnet build CyberCafe.slnx` → 0 errores, 0 advertencias.
- Tests: `dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj` → 93/93.
- GitHub: releases `v1.0.0` a `v1.0.4` con sus instaladores; README con tabla de descargas.
- Los cambios de esta entrega se suben a `main` en el commit final de este cierre.

## Entrega final (2026-11-30, v1.0.3 consolidada)

- `CyberCafe-Control v1.0.3.exe` generado con Inno Setup 6.7.4 y `-SelfContained`.
- Ubicación final: `/home/vanilors/Documentos/CyberCafe-Control v1.0.3.exe`.
- Copia local (no versionada): `instalador/CyberCafe-Control v1.0.3.exe`.
- Tamaño: `121129356` bytes.
- SHA256: `9b0522b3f2c8353a1df064d1f6fa2b950863d57ad622e5381195cecb460e5cb7`.
- Esta entrega reemplaza al instalador v1.0.3 anterior y reúne todos los cambios hechos:
  - Al terminar el mantenimiento desde el agente, la aplicación ya no se cierra; vuelve
    a la pantalla bloqueada y sigue viva en la bandeja.
  - Los empleados ya no ven ni pueden usar el mantenimiento desde la central; solo el
    perfil dueño. El servidor también rechaza la operación si el perfil no es dueño.
  - La primera tarjeta de Caja y turnos ahora dice **Otros Servicios** (solo cambió el
    texto, como pidió Lumy; el valor sigue siendo el total de sesiones).
  - **Total VENTAS** ahora suma **Ventas en efectivo + Ventas QR**.
  - El icono de la app vuelve al de la **v1.0.0** en central, agente e instalador, porque
    se ve bien en la bandeja y en los procesos de segundo plano.
- El icono actual (v1.0.2 en adelante) quedó aparte en
  `/home/vanilors/Documentos/Icono-CyberCafe-alternativo.ico`
  (137213 bytes, SHA256
  `8fba9c9943c002dc5a31233b4979eb72014b7fa50105a4a0639788effad228d5`) para que Lumy
  lo aplique manualmente en Windows si lo desea.
- Las versiones 1.0.4 y 1.0.5 se eliminaron para evitar confusión; todos sus cambios están
  incluidos en esta 1.0.3 consolidada. Se conservan `CyberCafe-Control v1.0.2.exe` y
  `v1.0.1.exe` en Documentos.
- Build: `dotnet build CyberCafe.slnx` → 0 errores, 0 advertencias.
- Tests: `dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj` → 89/89.
- Los cambios de esta entrega se suben a `main` en el commit final de este cierre.

## Entrega final (2026-11-29, v1.0.2)

- `CyberCafe-Control v1.0.2.exe` generado con Inno Setup 6.7.4 y `-SelfContained`.
- Ubicación final: `/home/vanilors/Documentos/CyberCafe-Control v1.0.2.exe`.
- Copia en repo: `instalador/CyberCafe-Control v1.0.2.exe`.
- Tamaño: `121049952` bytes.
- SHA256: `10a168154f47c99c7f9ff1adf742665e6ffc73439bb28e772f1ee253b1487910`.
- `CyberCafe-Control v1.0.1.exe` se conserva en Documentos, como pidió Lumy.
- Build: `dotnet build CyberCafe.slnx` → 0 errores, 0 advertencias.
- Tests: `dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj` → 88/88.
- Los cambios de esta entrega se suben a `main` en el commit final de este cierre.

## Entrega final (2026-11-29, v1.0.1)

- `CyberCafe-Control v1.0.1.exe` generado con Inno Setup 6.7.4 y `-SelfContained`.
- Ubicación final: `/home/vanilors/Documentos/CyberCafe-Control v1.0.1.exe`.
- El instalador anterior `CyberCafe-Control v1.0.0.exe` se movió a
  `/tmp/opencode/respaldos`; ya no queda en Documentos ni en `instalador/`.
- Tamaño: `121006440` bytes.
- SHA256: `b75a2b91a56d679465bc6584c1e76b3bb051c801143fcdbc61d38a6c276f168c`.
- Instalación silenciosa probada bajo Wine para Servidor y Cliente; el cliente crea el
  acceso `CyberCafe-Control Agente` en `ProgramData\...\StartUp`, así que arranca para
  cualquier usuario de la PC. Un usuario estándar no puede desactivarlo para todos;
  un administrador de Windows sí, y eso no se puede impedir de forma fiable.

## Estado al guardar (2026-11-24)

- `dotnet build CyberCafe.slnx` → 0 errores, 0 advertencias.
- `dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj` → 79/79 (nuevas pruebas de almacén de sesión, traspaso, PDF por módulo, casillas/agotado de Productos, recursos incluidos y logo fijo).
- Central activa, `/health` → 200.
- Copias de seguridad:
  - `/tmp/opencode/cybercafe-codigo-20261123.tar.gz`
  - `/tmp/opencode/comparativas/CashView.axaml.base-20261123`
  - `/home/vanilors/Descargas/CashView-CORRECTO.axaml`

## Estado al guardar (2026-11-30, v1.0.3 consolidada)

- Lumy pidió unificar en una sola versión **1.0.3** todos los cambios hechos hasta ahora y
  eliminar 1.0.4 y 1.0.5 para evitar confusión.
- Cambios incluidos en esta 1.0.3:
  - Terminar mantenimiento desde el agente sin cerrar la aplicación.
  - Mantenimiento solo para el dueño en la central, validado también en el servidor
    (`SetMaintenanceAsync` exige `EmployeeRole.Owner`).
  - Primera tarjeta de Caja y turnos con el texto **Otros Servicios** (solo el texto).
  - **Total VENTAS** = Ventas en efectivo + Ventas QR.
  - Icono de la app de la **v1.0.0** en central, agente e instalador.
- El icono actual (v1.0.2 en adelante) quedó en
  `/home/vanilors/Documentos/Icono-CyberCafe-alternativo.ico` para uso manual en Windows.
- `dotnet build CyberCafe.slnx` → 0 errores, 0 advertencias.
- `dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj` → 89/89.
- Instalador `CyberCafe-Control v1.0.3.exe` generado y copiado a Documentos.
  Tamaño: `121129356` bytes. SHA256:
  `9b0522b3f2c8353a1df064d1f6fa2b950863d57ad622e5381195cecb460e5cb7`.
- Las versiones `CyberCafe-Control v1.0.4.exe` y `v1.0.5.exe` se eliminaron de Documentos
  e `instalador/`. Se conservan `v1.0.2.exe` y `v1.0.1.exe`.

## Estado al guardar (2026-11-29, v1.0.2)

- Cambios pedidos por Lumy: confirmación al añadir tiempo en PCs/billares/consolas; medio
  de pago Efectivo/QR al marcar “Vendí” en Productos; selector de 1-4 mandos para consolas
  PS5 con cobro `tarifa × mandos × tiempo`; terminar mantenimiento desde bandeja/pantalla
  del agente con clave de dueño.
- `dotnet build CyberCafe.slnx` → 0 errores, 0 advertencias.
- `dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj` → 88/88.
- Instalador `CyberCafe-Control v1.0.2.exe` generado y copiado a Documentos.
  Tamaño: `121049952` bytes. SHA256:
  `10a168154f47c99c7f9ff1adf742665e6ffc73439bb28e772f1ee253b1487910`.
- Se conserva `CyberCafe-Control v1.0.1.exe` en Documentos.

## Estado al guardar (2026-11-29, v1.0.1)

- `dotnet build CyberCafe.slnx` → 0 errores, 0 advertencias.
- `dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj` → 88/88 (incluye las pruebas nuevas de `mciSendStringW`, cambio de máquina, monitoreo de pantalla y dos regresiones de `SQLITE_READONLY`, una con la base física abierta en modo solo lectura).
- Instalador `CyberCafe-Control v1.0.1.exe` en Documentos; SHA256
  `b75a2b91a56d679465bc6584c1e76b3bb051c801143fcdbc61d38a6c276f168c`. La v1.0.0 quedó
  respaldada en `/tmp/opencode/respaldos`.

## Cambio visual (2026-11-24)

- Pantalla de bloqueo del agente: el degradado azul → lila se reemplazó por `Assets/fondobloq.jpg` (`ImageBrush`, `UniformToFill`, centrada).
- La imagen se copió desde `Descargas/fondobloq.jpg` (JPEG 1920x1079, 756 KB); se conservó el JPG porque Avalonia lo carga directamente y PNG sería más grande sin ganar calidad.
- Se ocultó el recuadro del reloj cuando el estado es `Locked` (antes mostraba «Equipo bloqueado» y «—» debajo del logo). Sigue visible en sesión y mantenimiento mediante `ShowCountdownPanel`.
- Acceso de la central: se quitó todo el texto del panel izquierdo («Bienvenido a ZonaGamer», descripción, viñetas, notas de claves/servidor) y se puso `Assets/logo.png` en grande sobre el degradado. No se encontró `Descargas/logo.png`; se usó `Descargas/Logo_Zona-Gamer.png` (668x373, 195 KB) copiado a `Assets/logo.png`.
- Miniventana del agente: nueva fila **TIEMPO TRANSCURRIDO** con `ElapsedText` (`HH:MM:SS` desde el inicio de la sesión), actualizada en `OnTick()` y añadida al tooltip de la bandeja.

## Validación pendiente en Windows

- Probar audio WAV en la PC de prueba.
- Probar cerrar con la X → icono de bandeja → **Abrir ventana**: debe volver a aparecer y no cerrarse solo.
- Probar **Salir del programa...** y volver a abrir: debe entrar directo con el último perfil, sin pedir clave.
- Probar **Cerrar sesión** y volver a abrir: debe pedir perfil y clave otra vez.
- Probar el acceso: el panel izquierdo debe mostrar solo el logo grande, sin texto.
- Probar en Windows el mantenimiento del agente: entrar desde la pantalla de bloqueo,
  pulsar **Terminar mantenimiento** (botón y menú de bandeja), escribir la clave del
  dueño y confirmar que el agente vuelve a la pantalla bloqueada sin cerrarse.
- Probar con un perfil de **empleado** que la ventana de sesión de una PC no muestre el
  panel de Mantenimiento, y que con el perfil **dueño** sí aparezca y funcione.
- Abrir **Caja y turnos** y confirmar que la primera tarjeta dice **Otros Servicios** y que
  **Total VENTAS** coincide con la suma de **Ventas en efectivo + Ventas QR**.
- Probar una sesión libre en el agente: la miniventana debe mostrar el cronómetro avanzando y el tooltip del icono debe incluir el tiempo transcurrido.
- Probar cerrar un turno con una sesión libre y otra prepaga activas, abrir el turno siguiente con otro perfil y verificar que ambas siguen en el salón a nombre del nuevo perfil; al finalizar, el cobro debe aparecer en el turno nuevo.
- Probar que **Otros servicios** aparece debajo de Consolas, que ya no existe `+ Otro servicio` en Caja y turnos y que el cobro aparece en el historial de ambos sitios.
- Probar **Generar PDF** en PC, Billar, Consolas y Otros servicios: cada archivo debe contener solo el historial de ese módulo; el PDF de Caja y turnos debe seguir mostrando el turno completo.
- Probar el PDF de Caja y turnos: debe incluir hora de entrada y salida, resumen sencillo e historial de compras/sesiones de más nuevo a más viejo.
- Probar que un producto con stock 5 genera 5 casillas, que al marcarlas no baja el número de casillas y que al marcar la última diga «Agotado: producto».
- En una instalación nueva, verificar que aparecen el logo Zona Gamer fijo (sin **CC** y sin pestaña Marca), el QR de Banco Fie y que suena Bitter Sweet Symphony al agotarse el tiempo de un billar/consola. Cambiar la canción en Ajustes → Alarma y comprobar que el cambio se conserva.
- Seguir `docs/PROTECCION_CLIENTES.md` para crear la cuenta estándar de clientes y dejar la cuenta administradora del dueño con contraseña.
- Con la central abierta e iniciada sesión, abrir el acceso **CyberCafe-Control Servidor** dos o más veces: debe aparecer siempre la misma ventana con los perfiles y el turno ya cargados; no debe aparecer un login nuevo ni un segundo proceso en el Administrador de tareas.
- Probar lo mismo desde otro usuario de Windows: la segunda apertura debe traer al frente la central de la sesión original.
- Verificar que al ejecutar Servidor y Agente aparece el logo Zona Gamer en la ventana, en la barra de tareas, en el Administrador de tareas y en los accesos de Menú Inicio/Inicio; fijar la app a la barra de tareas debe mostrar el mismo logo.
- En Ajustes → Alarma → **Probar sonido** con el MP3 de Bitter Sweet Symphony: no debe aparecer el error `MciSendString`; debe sonar el MP3. Si la PC no tiene codec MPEG, debe aparecer solo el aviso de codec y sonar el timbre WAV de respaldo.
- Abrir una PC desde el módulo de PCs y pulsar **Ver pantalla**: debe iniciar el monitoreo y mostrar la imagen en vivo cada 2 segundos; al cerrar esa ventana debe dejar de capturar. Probar **Marcar actividad** y comprobar que queda en el historial del turno.
- Con sesiones activas, probar **Cambiar PC**, **Cambiar billar** y **Cambiar consola**: el tiempo restante y el cobro deben ser los mismos en la nueva máquina; la PC origen debe quedar bloqueada y la destino con la sesión. Verificar que no aparece un cobro nuevo y que el historial muestra `sesion-movida`.
- Para reproducir el error de permisos a propósito: cerrar la central, poner `C:\ProgramData\CyberCafe\cybercafe.db` en solo lectura, abrir la central e intentar cerrar un turno. Debe aparecer el aviso nuevo con la ruta y los pasos, **no** el texto `SQLite Error 8`. Luego ejecutar `Reparar permisos.ps1` como Administrador y confirmar que el cierre funciona y que el turno sigue abierto hasta que el aviso desaparece.
