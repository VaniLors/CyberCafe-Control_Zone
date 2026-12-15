# Estado del proyecto · punto de reanudación

Última actualización: 2026-12-14 · Estado: **versión definitiva (`1.1.1`)**

> Lumy pidió la **1.1.1** como versión definitiva del proyecto. Incluye todo lo de
> la 1.1.0 y además: al cerrar un turno, los productos se restablecen a la
> **cantidad predeterminada del dueño** (la que el dueño configuró en Productos),
> para que el siguiente empleado empiece con el número correcto aunque el turno
> anterior haya vendido o cambiado cantidades. Los iconos se mantienen sin cambios.
> El instalador 1.1.1 está en GitHub Releases con botón de descarga.

## Lo que ya está terminado

- Solución .NET 10 con proyectos `Contracts`, `Domain`, `Data`, `Server`, `Desktop`, `Agent` y pruebas.
- Central de escritorio Avalonia con:
  - Login por perfil y clave compartida del personal. La central recuerda el último
    perfil en `central.session.json` y lo restaura al reabrir, incluso después de
    cerrar con la X o desde la bandeja. «Cerrar sesión» sí borra el dato y vuelve a
    pedir clave; si otra persona va a usar la central, usa siempre **Cerrar sesión**.
    La pantalla de acceso ya no tiene texto descriptivo a la izquierda: solo el logo
    `Assets/logo.png` en grande sobre el degradado.
  - Turnos de caja con **Caja Inicial** (efectivo anotado al abrir), **caja chica**
    (efectivo cobrado en el turno) y venta de sesiones desglosada en PC, Billar y
    Consolas. El resumen quedó unido a «Turno actual»; en el panel lateral se muestra
    el historial del turno: sesiones con hora de entrada/salida, monto y perfil, y todas
    las ventas y movimientos con su hora. Ingresos, gastos, retiros y cierre con diferencia.
    Al abrir turno, el personal anota la Caja Inicial y las cantidades de productos
    que le dejaron (nombre fijo, solo cantidad editable, botón «Continuar»); el dueño
    abre directamente sin ese conteo. Esa cantidad pasa a ser la **Cantidad real** del
    producto en el módulo Productos, así que puede bajarla o subirla según lo que haya
    ese día, incluso dejarla en 0. Al **cerrar el turno**, los productos vuelven a la
    cantidad predeterminada que el dueño configuró en Productos. El conteo también se
    guarda en la columna JSON
    `Shifts.InitialProductCounts` y se muestra en «Productos dejados al abrir».
    El texto del resumen es breve: Caja inicial, Ventas de internet (PC), Ventas juegos
    de mesa (billar + consolas), Ventas de otros servicios, Venta de productos y Total
    ventas; debajo, Ventas en efectivo, Ventas QR (registradas pero no sumadas) y Total
    VENTAS (sin QR). Las impresiones y cobros sueltos se registran como venta manual
    (`SaleKind.Manual`) desde el módulo **Otros servicios**, con concepto, monto y medio
    de pago; el concepto aparece en el historial del turno y en el de ese módulo.
    El botón **Generar PDF** (y el **PDF** de cada turno del historial) genera en A4 un
    **historial sencillo**: datos del turno con **hora de entrada y hora de salida**,
    resumen breve (caja inicial, ventas, efectivo, QR y total en caja), productos
    dejados al abrir y una sección **HISTORIAL DEL TURNO** con lo que pidieron o
    compraron, **en orden descendente** (más reciente primero). Ya no aparece la lista
    técnica de ingresos/gastos/retiros en ese historial. Los turnos cerrados cargan su
    historial con `GetShiftDetailAsync`.
    **Cerrar turno ya no exige terminar las sesiones:** las sesiones libres o prepagas
    activas se quedan vivas y, al abrir el siguiente turno, se traspasan a esa persona
    y a ese turno (`sesion-traspasada`). El cobro pendiente (total en libre, extra en
    prepago) se contabiliza en el turno que relevó; el prepago cobrado al inicio sigue
    en el turno anterior. El nombre de quien inició la sesión se conserva en `Notes`.
  - Módulos independientes de PCs, Billar y Consolas, con contadores y resumen propios.
    Las tarjetas usan color puro: verde `#33DE4F` (libre/sin uso) y celeste `#33D8DE`
    (en uso), con texto oscuro legible; sin conexión y mantenimiento conservan sus
    tonos apagados. El dueño puede añadir recursos con código sugerido y eliminarlos
    desde el mismo
    módulo; la baja conserva el historial desactivando el recurso cuando ya tiene
    sesiones.
    Cada módulo lleva su botón **Generar PDF**: genera un A4 con el historial **solo de
    ese módulo** dentro del turno abierto (sesiones de PC, de billar o de consolas;
    servicios sueltos en Otros servicios). Caja y turnos conserva su PDF del historial
    completo del turno.
  - **Otros servicios** como módulo propio debajo de Consolas: tabla con hora, concepto,
    detalle y monto de cada cobro suelto, total del turno, botón **+ Otro servicio** y
    su **Generar PDF**. Antes ese botón estaba en Caja y turnos; ahora solo está aquí.
  - Sesiones libres y prepagas, extensión y cobro. **Cancelar sesión** está disponible
    para todos los perfiles solo en sesiones libres y únicamente durante los primeros
    5 minutos: pasado ese tiempo el botón desaparece y la central rechaza el intento.
    Las sesiones prepago no se pueden cancelar.
  - **Productos y ventas** como tabla tipo Excel: **Detalle | Cantidad | Precio | Vendí…**.
    Hay **una casilla por unidad anotada**: si el dueño pone 5 galletas, la fila genera
    solo **5 casillas**. Cada casilla «Vendí» se marca con una **X** (= una unidad
    vendida) y se cobra al instante en efectivo; queda vacía si no se vendió. Tocar una
    X abre la ventana de motivo (ej. «estaba vencido»), anula esa venta concreta,
    devuelve el stock y deja constancia en el historial. Al vender la última unidad la
    fila muestra **«Agotado: producto»** en rojo y el aviso dice cuál se agotó. Los
    productos sin stock definido conservan 15 casillas y nunca marcan agotado. La
    columna **Total** suma cada fila y la fila final **Total-Ventas** suma todas las
    ventas del turno. **+ Nuevo producto** crea una fila abajo; el botón **⋮** abre
    categoría y stock. Sin imágenes ni botones Elegir/Quitar en este módulo, y Ajustes
    ya no tiene pestaña de productos.
  - Imagen por producto desde URL o archivo local, copiada a la carpeta de datos para
    que siga funcionando sin internet. La interfaz de Productos ya no muestra imágenes
    ni botones Elegir/Quitar; las fotos antiguas se conservan en la base.
  - Imagen del QR de cobro configurable en Ajustes → Pagos QR, visible en la ventana
    de sesión y en el punto de venta al elegir QR / transferencia.
  - Logo **Zona Gamer** fijo: ya no hay pestaña de Marca en Ajustes. Se ve en el acceso
    y en la barra lateral de la central, y centrado y ampliado en la pantalla de bloqueo
    del agente sobre `Assets/fondobloq.jpg`. El agente lleva el mismo logo incrustado,
    así que nunca sale el monograma CC aunque falte la central o la caché. El recuadro
    del reloj se oculta cuando el equipo está bloqueado y vuelve a aparecer durante
    sesiones o mantenimiento.
  - Alarma de fin de tiempo para billares y consolas: aviso abajo a la derecha,
    sonido en bucle con botón **Detener alarma** y audio personalizable en
    Ajustes → Alarma. El aviso muestra el motivo si el audio no se pudo reproducir;
    WAV es recomendable porque no depende del codec MP3 de Windows.
  - Historial de Caja limitado a los últimos 5 turnos, con perfil y monto generado.
  - Historial del turno en PDF: botón **Generar PDF** en Caja y turnos y botón **PDF**
    en cada fila del historial. Genera un A4 con resumen breve, productos dejados al
    abrir, sesiones y ventas/movimientos, y lo guarda en **Descargas**
    (`yyyy-MM-dd_Historial_Nombre_Id.pdf`). Incluye paginación automática y funciona
    también con turnos cerrados. No requiere impresora ni drivers.
  - Gestión de perfiles en Ajustes → Perfiles: el dueño crea empleados y los elimina
    definitivamente (junto con su historial) tras confirmar en una ventana
    «¿Estás seguro?» con **Sí, eliminar** / **Cancelar**. También reactiva perfiles
    inactivos de bases anteriores. Nunca puede borrar el perfil de dueño ni uno con
    turno o sesión activos.
  - Foto o logo por perfil: clic en la tarjeta inferior izquierda revela **Editar**;
    cada empleado sube su propia imagen (archivo o URL) y la central guarda una copia.
    La foto se ve en acceso, Ajustes y barra lateral; el nombre y los perfiles ajenos
    solo los edita el dueño.
  - Perfiles Dueño, Luis, Andres y Willy; las bases existentes reconcilian Andres como
    activo y dejan a Victor inactivo sin borrar su historial.
  - Ajustes de tarifas, equipos, red, pagos QR, alarma, marca, perfiles y claves. En **Ajustes → Equipos** el
    alta es un formulario simple de nombre + tipo + tarifa (existente o nueva creada
    ahí mismo); la lista permite editar, activar y desactivar, y el equipo aparece en
    su módulo.
  - Confirmación antes de cerrar sesión para evitar salidas accidentales. En Windows y
    macOS la **X** del central oculta la ventana en la bandeja sin cortar turno, sesión
    ni SignalR; el menú del icono tiene **Abrir ventana** y **Salir del programa...**
    con confirmación. En Linux la X cierra normalmente porque la bandeja no es fiable.
  - Agente con icono de bandeja y miniventana de sesión: tiempo restante, hora de
    inicio, **cronómetro de tiempo transcurrido** (HH:MM:SS, también en el tooltip
    del icono) y monto (la central envía la tarifa congelada de la sesión). Durante
    la sesión la pantalla de bloqueo se oculta y vuelve al terminar.
  - Instalador Inno Setup (`scripts/instalar.iss`) con elección Servidor/Cliente,
    accesos directos, arranque automático y regla de firewall para la central.
- Agente Avalonia con pantalla de bloqueo, configuración por IP/puerto/código/clave,
  persistencia local, reconexión, mantenimiento y órdenes de suspensión, apagado y
  reinicio. El panel «Control del equipo» de cada PC puede usarlo cualquier perfil
  (dueño o personal); el alta/baja de equipos sigue siendo solo del dueño.
  La clave de agentes es corta (`XXXX-XXXX`, sin I/O/0/1) y se copia desde Ajustes > Red;
  las bases existentes migran a ese formato conservando la clave larga anterior como
  válida para no desconectar agentes ya configurados.
- Servidor SignalR embebido en la central (`0.0.0.0:5080`).
- Documentación:
  - `README.md`
  - `docs/DISENO.md`
  - `docs/RED-Y-QR.md`
- Scripts:
  - `scripts/abrir-puerto-firewall.ps1`
  - `scripts/publicar.ps1`
  - `scripts/instalar.iss` (Inno Setup, versión `1.1.1`)
  - `scripts/compilar-instalador.ps1`

## Verificación actual

```bash
dotnet build CyberCafe.slnx
# 0 advertencias, 0 errores

dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj
# 94 pruebas correctas
```

Verificado en este cierre de v1.1.1 (2026-12-14): build 0/0 y tests 95/95.

Incluye una prueba de integración real que levanta Kestrel + SignalR y conecta un
cliente como si fuera un agente.

## Despliegue 1.1.1 (definitiva, 2026-12-14)

Sí se puede desplegar. La condición sigue siendo **probarlo antes en las PCs reales**.

### Cambios incluidos en 1.1.1

- **No se puede cerrar sesión con un turno abierto**: al pulsar «Cerrar sesión», si
  el perfil actual tiene su turno de caja abierto, la central muestra un aviso y no
  cierra la sesión. Primero hay que cerrar el turno en «Caja y turnos».
- **El dueño salta la ventana de apertura**: al iniciar sesión, el turno del dueño se
  abre directo con **Caja Inicial en 0** y sin contar productos, así que no ve la
  ventana de Caja Inicial/productos. Si abre el turno desde la cabecera o desde Caja,
  tampoco la ve. Los demás perfiles siguen usando esa ventana.
- **Cantidades editables para el personal**: en la ventana de apertura, cada producto
  tiene su cantidad editable con botones **−** y **+**. Al tocar el campo se selecciona
  el número para escribir el correcto, y lo escrito se guarda aunque no se cambie de
  campo. Una casilla vacía cuenta como 0.
- **La cantidad contada queda como Cantidad real**: al abrir el turno, el número que
  puso el empleado actualiza el stock del producto en **Productos**, tanto si lo baja
  como si lo sube, incluso si lo deja en 0. Los productos que no se contaron conservan
  su cantidad, y los que no controlan inventario no se tocan sin querer.
- **Al cerrar el turno, los productos vuelven al número del dueño**: el stock se
  restablece a la cantidad predeterminada que el dueño configuró en Productos, para que
  el siguiente turno empiece con el número correcto aunque se hayan vendido o cambiado
  unidades.
- **Iconos sin cambios**: se mantienen el icono de la central, el del agente y el del
  instalador.
- Todo lo demás de la 1.0.4 se mantiene.

### Instalador final

- `CyberCafe-Control v1.1.1.exe` (Inno Setup 6.7.4), compilado con `-SelfContained`.
- Ubicación: `/home/vanilors/Documentos/CyberCafe-Control v1.1.1.exe`
- Copia local (no versionada): `instalador/CyberCafe-Control v1.1.1.exe`
- Tamaño: `121197961` bytes.
- SHA256: `845995610fb5106c1d595146b51f479502cd31e2818742c7ec1727c18adef568`.
- Build: `dotnet build CyberCafe.slnx` → 0 errores, 0 advertencias.
- Tests: `dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj` → 95/95.
- GitHub Releases: la **1.1.1** es la definitiva; los instaladores anteriores
  siguen disponibles y la beta 0.9.1 conserva su ZIP. El README tiene una tabla con
  botón de descarga por versión.

## Despliegue 1.0.4 (2026-12-03)

Sí se puede desplegar. La condición sigue siendo **probarlo antes en las PCs reales**,
igual que con la 1.0.3.

### Cambios incluidos en 1.0.4

- **Cancelar sesión en prepago**: «Cancelar sesión» ya no depende del tipo de sesión.
  Se puede cancelar una sesión libre o prepago desde cualquier perfil durante los
  primeros 5 minutos; después de ese tiempo la central la rechaza.
- **Cantidad de productos editable por el dueño**: en Productos, la columna
  **Cantidad** es un campo editable solo para el perfil dueño. Al guardar, ese valor
  se conserva como stock y se regeneran las casillas «Vendí». El personal sigue
  anotando solo lo recibido y puede omitir el conteo.
- **Una sola instancia del agente**: si se abre el agente varias veces, la segunda
  ejecución no crea otra ventana ni otro proceso; avisa a la primera y trae al frente
  la ventana correspondiente (configuración, miniventana o bloqueo).
- Todo lo demás de la 1.0.3 se mantiene.

### Instalador final

- `CyberCafe-Control v1.0.4.exe` (Inno Setup 6.7.4), compilado con `-SelfContained`.
- Ubicación: `/home/vanilors/Documentos/CyberCafe-Control v1.0.4.exe`
- Copia local (no versionada): `instalador/CyberCafe-Control v1.0.4.exe`
- Tamaño: `121129661` bytes
- SHA256: `eac283f4fc77ce5f48f69e55cd734b880808caa8809aa47a2002f16425f1960e`
- Build: `dotnet build CyberCafe.slnx` → 0 errores, 0 advertencias.
- Tests: `dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj` → 93/93.
- GitHub Releases: instaladores de 1.0.0, 1.0.1, 1.0.2, 1.0.3 y 1.0.4 publicados;
  la beta 0.9.1 conserva su ZIP. El README tiene una tabla con botón de descarga
  por versión.

## Despliegue 1.0.3 (consolidada)

Sí se puede desplegar. La condición sigue siendo **probarlo antes en las PCs reales**,
porque aquí solo se puede verificar compilación, pruebas, el servidor HTTP y la
instalación silenciosa bajo Wine; la interfaz de Windows, el sonido MCI real, la captura
GDI real, las ACL NTFS y el icono real de barra de tareas no se pueden validar en Linux.

### Cambios incluidos en 1.0.3 (consolidada)

- **Terminar mantenimiento desde el agente ya no cierra la aplicación**: al pulsar
  **Terminar mantenimiento** (botón de la pantalla de bloqueo o del menú de bandeja) se
  pide la clave del dueño, se sincroniza el bloqueo con la central y el agente vuelve a
  mostrar la pantalla bloqueada. El proceso queda vivo en la bandeja.
- Se fuerza `ShutdownMode.OnExplicitShutdown` y se muestra la ventana de bloqueo antes de
  abrir el diálogo, porque un diálogo modal sobre una ventana oculta terminaba sacando al
  agente. Si se cancela la clave, la ventana vuelve a ocultarse y el agente sigue en
  mantenimiento.
- **Mantenimiento solo para el dueño en la central**: el botón y el panel de mantenimiento
  de la ventana de sesión quedan ocultos para los perfiles de empleado. Además, el servidor
  rechaza `SetMaintenanceAsync` si el perfil no es `Owner`, aunque se llame por fuera de la
  interfaz.
- **Caja y turnos, tarjeta «Otros Servicios»**: la primera tarjeta del turno ahora muestra
  ese texto (antes decía «Venta de sesiones»). Lumy pidió cambiar solo el texto; el valor
  sigue siendo el total de ventas de sesiones.
- **Caja y turnos, Total VENTAS**: ahora suma **Ventas en efectivo + Ventas QR**, como pidió
  el dueño. El QR se refleja en ese total; la tarjeta «Total (sin QR)» del efectivo
  esperado en caja no cambia.
- **Icono de la app vuelve al de la v1.0.0**: se restauró `zona-gamer.ico` en central y
  agente desde el commit `6ba5c99`. Lumy indicó que ese icono se ve bien en la bandeja y
  en los procesos de segundo plano. El instalador (`SetupIconFile`) y los accesos directos
  usan el mismo icono.
- **Icono actual aparte**: el icono de v1.0.2 en adelante se guardó en
  `/home/vanilors/Documentos/Icono-CyberCafe-alternativo.ico` para que Lumy lo instale
  manualmente en los equipos Windows si lo desea.
- **Una sola entrega**: las versiones 1.0.4 y 1.0.5 se eliminaron para evitar confusión;
  todos sus cambios quedaron incluidos en esta 1.0.3 consolidada.

### Cambios incluidos en 1.0.2

- **Añadir tiempo (PCs, billares y consolas)**: antes de aplicar la extensión, se pide
  confirmación con **Sí, confirmar / No, cancelar**.
- **Productos**: al marcar una casilla **Vendí**, se elige medio de pago **Efectivo** o **QR**.
- **Consolas PS5**: se puede elegir **1 a 4 mandos** al iniciar sesión; el cobro es
  `tarifa base × mandos × tiempo`. La cantidad de mandos se guarda en la sesión y se muestra
  en el cobro, historial y PDF.
- **Agente en mantenimiento**: desde el icono de bandeja y desde la pantalla de bloqueo se
  puede **Terminar mantenimiento** con clave de dueño, sincronizando el bloqueo con la central.

### Instalador final

La entrega es un solo `CyberCafe-Control v1.0.3.exe` (Inno Setup 6.7.4), compilado con
`-SelfContained`: **trae el runtime .NET 10 dentro**, así que no hay que instalar nada
más en ninguna PC.

- Ubicación: `/home/vanilors/Documentos/CyberCafe-Control v1.0.3.exe`
- Copia local (no versionada): `instalador/CyberCafe-Control v1.0.3.exe`
- Tamaño: `121129356` bytes
- SHA256: `9b0522b3f2c8353a1df064d1f6fa2b950863d57ad622e5381195cecb460e5cb7`
- Icono alternativo (v1.0.2 en adelante) en Documentos:
  `/home/vanilors/Documentos/Icono-CyberCafe-alternativo.ico` (137213 bytes, SHA256
  `8fba9c9943c002dc5a31233b4979eb72014b7fa50105a4a0639788effad228d5`).
- Las versiones `CyberCafe-Control v1.0.4.exe` y `v1.0.5.exe` se eliminaron; todos sus
  cambios están incluidos en esta 1.0.3 consolidada.
- Los instaladores `CyberCafe-Control v1.0.2.exe` y `v1.0.1.exe` se conservan en
  Documentos, como pidió Lumy.
- Ya no se generan ZIPs.

El instalador incluye, sin copias manuales:

- logo `Logo_Zona-Gamer.png`, también incrustado en el agente como respaldo,
- fondo `fondobloq.jpg` de la pantalla de bloqueo,
- QR de cobro `Qr_cobro_Banco_Fie (2).png`,
- alarma `The Verve - Bitter Sweet Symphony [1lyu1KKwC74].mp3`.

`DefaultAssetSeeder` deja configurados logo, QR y alarma en la carpeta de datos. El
logo se repone en cada arranque para que nunca aparezca **CC**; el QR y la canción se
copian solo la primera vez, para no sobrescribir lo que el dueño cambie o quite.

En Windows, en la PC del dueño:

1. Ejecutar `CyberCafe-Control v1.0.3.exe` eligiendo **Servidor**. Abre el puerto 5080,
   crea los accesos y arranca la central automáticamente.
2. Entrar con dueño `admin` (o personal `1234`) y revisar Perfiles y Pagos QR antes de
   abrir el primer turno. Cambia la clave del dueño.
3. En **Ajustes → Alarma** se puede probar y cambiar la canción incluida.

En cada PC cliente: ejecutar el mismo instalador eligiendo **Cliente**, configurar IP
de la central, puerto `5080`, código de PC y clave. Para que los clientes no puedan
instalar virus descargados, crear una cuenta **usuario estándar** y dejar la contraseña
de administrador solo al dueño: Windows pedirá esa clave al intentar instalar algo.
Pasos en [docs/PROTECCION_CLIENTES.md](PROTECCION_CLIENTES.md).

Sobre «que no se pueda apagar en aplicaciones de inicio ni con el Administrador de
tareas»: el arranque queda en la carpeta **StartUp common** de Windows, así que un
usuario estándar no lo desactiva para todos. No se puede impedir que un
**administrador** lo desactive o cierre el proceso; Windows siempre permite a un
administrador hacerlo. Prometer lo contrario sería dar una seguridad falsa.

### Checklist antes de darlo por bueno

1. Probar la interfaz de escritorio en Windows de punta a punta:
   login → abrir turno → iniciar sesión → vender producto → cerrar sesión → cerrar turno.
2. Probar la central y un agente en dos PCs reales de la misma red.
3. Revisar el firewall con `scripts/abrir-puerto-firewall.ps1`.
4. Confirmar que la **X** oculta la central en la bandeja y que **Salir del programa...**
   cierra de verdad; comprobar que el icono de Zona Gamer de la v1.0.0 aparece en la
   barra de tareas y en la bandeja, también con la app en segundo plano. Si se prefiere
   el icono de v1.0.2 en adelante, aplicarlo manualmente desde
   `Documentos\Icono-CyberCafe-alternativo.ico`.
5. Generar un PDF en **Caja y turnos** y verificar que cae en `Descargas` y se imprime bien.
6. Confirmar que una instalación nueva arranca con el logo Zona Gamer fijo (sin **CC**
   ni pestaña de Marca), QR de Banco Fie y la canción Bitter Sweet Symphony; cambiar la
   canción en **Ajustes → Alarma** y verificar que se conserva. **Probar sonido** no debe
   mostrar el error `MciSendString`; si el MP3 no abre por codec, debe sonar el timbre de
   respaldo y avisar solo del codec.
7. Confirmar que **Detener alarma** corta el sonido.
8. Crear la cuenta `Cliente` como **usuario estándar** y comprobar que un instalador
   descargado pide la clave de administrador del dueño.
9. Probar que el agente aparece como `CyberCafe-Control Agente` en el arranque y que un
   usuario estándar no puede desactivarlo para todos.
10. Abrir una PC con sesión y pulsar **Ver pantalla**: deben llegar fotogramas cada 2 s,
    debe aparecer la aplicación en primer plano y **Marcar actividad** debe escribir una
    auditoría. Al cerrar la ventana, el agente debe dejar de capturar.
11. Probar **Cambiar PC / Cambiar billar / Cambiar consola** con sesiones activas: el tiempo
    y el cobro deben viajar a la nueva máquina, sin venta nueva, y la PC origen debe quedar
    bloqueada. Comprobar la auditoría `sesion-movida`.
12. Probar el aviso de base de datos de solo lectura: poner `cybercafe.db` en solo lectura,
    cerrar un turno y confirmar que aparece el mensaje con la ruta y los pasos, sin el texto
    `SQLite Error 8`. Ejecutar `Reparar permisos.ps1` como Administrador y verificar que el
    turno sigue abierto y que ahora sí cierra.

### NO incluido en 1.0.3

- Impresión directa (solo PDF; el dueño lo imprime manualmente).
- Integración real con pasarela QR (el QR se registra como medio de pago).
- Bloqueo duro dentro de la app (no se interceptan instaladores); se recomienda usar
  cuenta estándar de Windows y UAC, explicado en `docs/PROTECCION_CLIENTES.md`.
- Cuentas de clientes, tarjetas prepagas y crédito (“fiado”).
- Cola local en el agente para operar sin central.
- Migraciones de EF Core (la base se crea y se ajusta sola al arrancar).

## Comandos para retomar

```bash
dotnet build CyberCafe.slnx
dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj
dotnet run --project src/CyberCafe.Desktop/CyberCafe.Desktop.csproj
dotnet run --project src/CyberCafe.Agent/CyberCafe.Agent.csproj
```

Credenciales iniciales: personal `1234`, dueño `admin`.
