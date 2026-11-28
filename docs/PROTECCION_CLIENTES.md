# Evitar que los clientes instalen programas en las PCs

Lumy preguntó si CyberCafé podía pedir la clave del dueño cuando alguien intentara
instalar algo descargado. La respuesta corta es: **la forma segura no es que el
programa lo intente interceptar, sino que Windows lo pida por sí mismo**.

CyberCafé no puede bloquear de forma fiable cualquier instalador: los archivos se
descargan con nombres raros, `msiexec.exe` es un proceso legítimo de Windows y un
programa portátil ni siquiera "instala". Poner una ventana propia de contraseña daría
una falsa sensación de seguridad porque se podría saltar fácilmente.

## La solución recomendada: cuenta de clientes estándar

Windows ya hace exactamente lo que se pide: si un cliente intenta ejecutar un
`setup.exe`, `msiexec` o cualquier instalador, aparece el Control de cuentas de
usuario (UAC) y pide la contraseña de un **administrador**. Si esa contraseña solo
la tiene el dueño, el cliente no puede instalar.

### En cada PC cliente

1. Entra con una cuenta de **administrador** (la del dueño).
2. Abre **Configuración → Cuentas → Otros usuarios → Agregar a otro usuario**.
3. Crea una cuenta, por ejemplo `Cliente`, y elige el tipo **Usuario estándar**
   (**no** administrador).
4. Ponle una contraseña que sepas tú. Esa cuenta es la que usarán los clientes.
5. Instala `CyberCafe-Control v1.0.0.exe` eligiendo **Cliente**. El acceso
   `CyberCafe-Control Agente` se crea para todos los usuarios y arranca al iniciar
   sesión.
6. Configura la IP de la central dentro del agente con esa cuenta estándar.
7. Cierra la sesión del administrador y deja la PC entrando como `Cliente`.

Desde entonces, al dar doble clic en un archivo descargado:

- si es un instalador, Windows pedirá la clave del administrador del dueño;
- si el cliente no la tiene, no se instala;
- CyberCafé sigue funcionando normalmente porque el agente corre como usuario estándar.

### Importante

- La clave `admin` de CyberCafé **no es** la clave de Windows. Son dos claves
  distintas. Cambia la del dueño en **Ajustes → Perfiles** y cambia también la
  contraseña de la cuenta administradora de Windows.
- No compartas la contraseña de administrador de Windows con el personal.
- Si quieres que el personal pueda cobrar pero no cambiar claves, usa el perfil
  de personal (`1234`) dentro de CyberCafé; eso no lo hace administrador de Windows.

## Extra: bloquear también los ejecutables portátiles

La cuenta estándar evita instalaciones, pero un `.exe` portátil puede ejecutarse sin
instalar. Para un bloqueo más fuerte, en ediciones Windows Pro/Enterprise se puede
usar **AppLocker** o **Windows Defender Application Control**:

1. `Win + R` → `secpol.msc` (o `gpedit.msc`).
2. **Directivas de control de aplicaciones → AppLocker → Reglas ejecutables**.
3. Crear una regla de **Denegar** para el grupo `Usuarios` sobre
   `C:\Users\*\Downloads\*.exe` y `C:\Users\*\Desktop\*.exe`.
4. Aplicar con `gpupdate /force` y probar con un instalador inocuo.

Si la edición de Windows no trae AppLocker, la cuenta estándar + UAC sigue siendo la
protección básica y suficiente para el problema de los virus instalados.

## Resumen para Lumy

- Sí se puede lograr lo que pediste, y Windows es quien debe pedir la clave.
- No hace falta parchear CyberCafé para eso; baja los clientes a **usuario estándar**.
- Yo dejé el instalador con `CyberCafe-Control Agente` en el arranque de **todos los
  usuarios** para que esto funcione sin que nadie tenga que iniciar sesión como
  administrador.

## Sobre desactivar el arranque

El acceso está en la carpeta de inicio común de Windows, así que un **usuario estándar**
no puede quitarlo para las demás cuentas. Si la cuenta `Cliente` intenta desactivarlo en
**Administrador de tareas → Inicio**, Windows le pide la clave del administrador.

Un **administrador** sí puede desactivarlo, borrar el acceso o cerrar el proceso. Ningún
programa de usuario puede impedirlo de forma fiable: el administrador manda en Windows.
Por eso no se promete que sea «a prueba de administrador»; la protección real está en
que el dueño es el único que tiene esa clave.
