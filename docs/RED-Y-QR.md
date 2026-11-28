# Red local, IPs, firewall y contabilidad del QR

Guía práctica para dejar la central y los equipos hablando entre sí, y para que el
dinero cobrado por QR no descuadre la caja.

---

## 1. Cómo se conectan las piezas

La **central inicia un servidor** en el puerto `5080` y escucha en todas las
interfaces de red (`0.0.0.0`). Cada **agente inicia la conexión** hacia la IP de la
central.

```text
PC cliente (agente)  ──►  IP de la central : 5080  ──►  Central (Kestrel + SignalR)
```

Esto tiene dos ventajas:

- Solo hay que abrir el puerto en la **central**, no en cada PC.
- Aunque la central cambie de IP, solo se reconfiguran los agentes una vez (o se
  reserva la IP en el router).

La central **no** necesita internet. Si el router entrega internet, perfecto, pero el
sistema funciona igual con la red local aislada.

---

## 2. Qué es una IP y por qué importa

Una IP es la dirección de una computadora dentro de la red. En una red doméstica o
de negocio suele verse así:

```text
Router:         192.168.1.1
Central:        192.168.1.10
PC-01:          192.168.1.101
PC-02:          192.168.1.102
Billar/PS5:     no necesitan IP en el sistema (se controlan desde la central)
```

Los números que importan son los tres primeros grupos (`192.168.1`). Todos los
equipos deben compartir ese prefijo y estar en la misma red.

### IP fija vs. dinámica

Por defecto el router asigna IPs dinámicas (DHCP). Eso puede hacer que la central
amanezca con otra IP y los agentes no la encuentren. Soluciones:

1. **Reserva DHCP por MAC (recomendado):** en el panel del router se asocia la MAC de
   la central a una IP fija. No hay que tocar Windows.
2. **IP estática en Windows:** *Configuración → Red → Propiedades del adaptador →
   IPv4*. Hay que configurar IP, máscara, puerta de enlace y DNS.
3. **Nombre de equipo:** en algunos routers se puede usar el nombre en lugar de la IP,
   pero la IP reservada es más predecible.

En la central, *Ajustes → Red y agentes* muestra las direcciones locales detectadas.
Usa la que corresponda a la red del local (normalmente `192.168.x.x` o `10.x.x.x`).

---

## 3. Puerto y firewall de Windows

El puerto por defecto es **TCP 5080**. Se puede cambiar en la base de datos
(`SettingKeys.Port`), pero la UI y los agentes usan 5080 por defecto.

### Abrir el puerto en la central

Ejecutar PowerShell **como Administrador**:

```powershell
.\scripts\abrir-puerto-firewall.ps1
```

El script crea una regla de entrada para TCP 5080 en el perfil de red privada. Si
usas otro puerto:

```powershell
.\scripts\abrir-puerto-firewall.ps1 -Port 5090
```

Para eliminar la regla:

```powershell
.\scripts\abrir-puerto-firewall.ps1 -Remove
```

### Comprobar que el puerto está escuchando

En la central, con la aplicación abierta:

```powershell
Get-NetTCPConnection -LocalPort 5080 -State Listen
```

Debe mostrar una línea con estado `Listen` y dirección local `0.0.0.0`.

### Comprobar desde una PC cliente

```powershell
Test-NetConnection 192.168.1.10 -Port 5080
```

`TcpTestSucceeded : True` significa que hay camino hasta la central. Si es `False`:
firewall, IP equivocada, red distinta o central cerrada.

### Reglas de red

- Usar un perfil de red **Privada**, no Pública.
- No exponer el puerto 5080 a internet ni hacer *port forwarding* en el router.
- Mantener la clave de agentes fuera de la vista de los clientes.
- Si hay Wi-Fi, usar WPA2/WPA3 y una red separada para invitados.
- Los equipos de clientes no necesitan internet para el control, pero sí lo necesitan
  si van a jugar online.

---

## 4. Configurar el agente

En la PC cliente:

1. Abrir `CyberCafe.Agent`.
2. Escribir la IP de la central (solo la IP, sin `http://` ni puerto).
3. Puerto: `5080`.
4. Código del equipo: debe coincidir exactamente con la central (`PC-01`, `PC-02`…).
5. Pegar la clave de agentes desde *Ajustes → Red y agentes*.
6. Guardar. La PC queda bloqueada y aparece en el salón.

El agente guarda la configuración en `agent.json`. Si Windows reinicia, el agente
vuelve a abrir la pantalla de bloqueo y se reconecta solo. Durante una sesión activa
la pantalla se oculta y el agente queda en la bandeja; al hacer clic en el icono se
abre una miniventana con tiempo restante, hora de inicio y monto.

La pantalla de bloqueo muestra el logo **Zona Gamer** centrado y más grande, sobre
`fondobloq.jpg`. El agente lo descarga de
`http://IP_DE_LA_CENTRAL:5080/branding/logo` al iniciar y lo actualiza cada minuto;
también conserva una copia en su carpeta de datos para mostrarlo sin red. Además lleva
el mismo PNG incrustado en su `.exe`: si no hay caché o la central no responde, usa ese
recurso y nunca aparece el monograma **CC**. Ya no hay opción para quitar el logo.

### Cambiar la configuración

En la pantalla de bloqueo, botón **Configurar equipo**:

- **Con conexión:** pide la clave del dueño y la verifica contra la central.
- **Sin conexión:** no se puede verificar; pide una confirmación explícita y advierte
  que solo el dueño o un técnico autorizado deben continuar.

---

## 5. Diagnóstico rápido

| Síntoma | Qué revisar |
| --- | --- |
| El agente dice “Clave de agente incorrecta” | Copiar de nuevo la clave desde Ajustes → Red; puede haber cambiado |
| “El código PC-XX no existe” | Crear el equipo en Ajustes → Equipos o corregir el código |
| “Solo las PCs usan el programa agente” | El código corresponde a un billar o PS5; usar un código de PC |
| La PC no aparece conectada | Firewall, IP, misma red, central abierta |
| Se conecta y se desconecta | Wi-Fi inestable, IP duplicada, antivirus bloqueando |
| La central muestra IP `127.0.0.1` | No hay red detectada; revisar cable/Wi-Fi del equipo central |
| La sesión sigue pero la PC no aparece | Corte de red: el agente sigue contando localmente; se corrige al reconectar |

Logs de la central: `<carpeta de datos>\logs`. En Windows, normalmente
`C:\ProgramData\CyberCafe\logs`.

---

## 6. Puesta en marcha paso a paso

1. **Instalar .NET** en la central y en las PCs (o publicar auto-contenido).
2. **Publicar** las aplicaciones con `.\scripts\publicar.ps1`.
3. Copiar `dist\central` a la PC del dueño y `dist\agente` a cada PC cliente.
4. Conectar todo al mismo router/switch.
5. Reservar la IP de la central en el router.
6. Abrir el puerto 5080 en la central con el script.
7. Abrir la central, cambiar las claves iniciales y revisar tarifas/productos.
8. En cada PC cliente, abrir el agente y configurarlo con IP, puerto, código y clave.
9. Verificar en el salón que todas las PCs aparezcan conectadas.
10. Hacer una prueba real: abrir turno, iniciar una sesión de 30 minutos, verificar el
    cobro y cerrar turno.

---

## 7. Funcionamiento sin internet y sin central

### Sin internet, con red local

Todo sigue funcionando: la central y los agentes se hablan por el router local. Las
sesiones, ventas y caja no dependen de internet.

### Sin central (se cerró o se cayó la PC del dueño)

- Las sesiones ya iniciadas siguen en el agente, con su cuenta regresiva local.
- Los prepagos se bloquean solos al terminar el tiempo.
- No se pueden abrir sesiones nuevas ni cobrar hasta que la central vuelva.
- Al reconectar, el agente se registra y la central restaura el estado de la sesión.

### Sin electricidad

Nada funciona. Para mitigar:

- UPS para la central (evita perder la base y el turno abierto).
- Configurar el arranque automático de la central y del agente.
- Guardar respaldos frecuentes de la carpeta de datos.

---

## 8. QR: cómo cobrarlo sin descuadrar la caja

### El problema

Si el negocio tiene un QR bancario y el empleado cobra 20 Bs por QR, ese dinero
**no está en el cajón**. Si el sistema lo sumara al efectivo esperado, al contar los
billetes faltarían 20 Bs y parecería un robo o un error.

### La solución implementada

El QR es un **medio de pago** más (`PaymentMethod.Qr`). Al cobrar una sesión o una
venta, el empleado elige QR. El sistema:

- Registra la venta con su monto y su medio de pago.
- Suma el QR a la columna **“QR / transferencia”**.
- **No** lo suma al efectivo esperado.
- Al cerrar turno muestra por separado: total vendido, efectivo, QR, tarjeta y otros.

```text
Total vendido        = efectivo + QR + tarjeta + otros
Efectivo esperado    = fondo + ventas en efectivo + ingresos - gastos - retiros
Diferencia de caja   = conteo real - efectivo esperado
```

El QR se controla contra el **extracto o la app bancaria**, no contra el cajón.

### Imagen del QR configurable

En **Ajustes → Pagos QR** el dueño carga la imagen del QR del negocio desde una URL o
un archivo local. La central guarda una copia administrada en la carpeta de datos
(`images/products/`) y la muestra en la ventana de sesión y en el punto de venta
cuando el cajero elige **QR / transferencia**.
Así el cliente escanea siempre el QR correcto, sin depender de capturas guardadas en
el escritorio ni de internet.

### Ejemplo de turno con efectivo y QR

Si en el mismo turno se cobran **Bs 20 de billar en efectivo** y **Bs 40 de una
sesión de PC por QR**, el resumen muestra:

```text
Efectivo             Bs 20
QR / transferencia   Bs 40
Total vendido        Bs 60
Efectivo esperado    fondo + Bs 20 + ingresos - gastos - retiros
```

Solo los Bs 20 se comparan contra los billetes del cajón. Los Bs 40 se cuadran contra
la app o el extracto bancario.

### Recomendaciones operativas

1. **Un solo QR del negocio**, no el QR personal de cada empleado. Si cada uno usa su
   cuenta, la conciliación se vuelve imposible.
2. **Verificar el abono antes de entregar** la consumición o habilitar la salida.
3. **Registrar la venta en el momento.** No acumular cobros QR para el final.
4. **Anotar la referencia** de la transferencia en las notas cuando el monto sea alto
   o haya dudas.
5. **Cuadrar el QR al cierre** contra el total que muestra la app bancaria del día.
6. **No usar “efectivo” para un cobro QR** “porque es más rápido”: eso descuadra la
   caja y oculta el error.
7. Si el cliente paga parte en efectivo y parte por QR, registrar **dos cobros
   separados**, cada uno con su medio de pago. Hoy cada venta o sesión guarda un solo
   `PaymentMethod`; no hay pago dividido dentro de un mismo cobro.

### Si más adelante se integra una pasarela

El flujo correcto sería:

1. Crear una venta **pendiente** con una referencia única.
2. Generar el QR dinámico con el monto exacto.
3. Esperar la confirmación del proveedor (webhook o consulta periódica).
4. Conciliar monto + referencia.
5. Marcar la venta como pagada y recién entonces habilitar el producto/salida.
6. Si expira, cancelar la venta pendiente sin afectar la caja.

Mientras no exista esa integración, el QR manual con verificación humana es la opción
más segura y la que implementa esta base.

---

## 9. Seguridad de la red

- La comunicación es HTTP dentro de la LAN. Para un negocio pequeño es aceptable,
  pero cualquiera en la misma red podría sniffear el tráfico. Si se quiere endurecer:
  HTTPS con certificado local, VLAN para los equipos, o una red separada para
  clientes.
- La clave de agentes es una credencial compartida. No la publiques en carteles ni la
  dejes en el escritorio.
- Cambia las claves iniciales (`1234`, `admin`) antes de operar.
- No expongas la central a internet. Si algún día se necesita acceso remoto, usar una
  VPN, no abrir el puerto al mundo.
- El bloqueo de pantalla no impide `Ctrl+Alt+Del`. Para un kiosco real, usar una
  cuenta restringida de Windows o Assigned Access.
