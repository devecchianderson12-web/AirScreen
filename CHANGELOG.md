# Changelog

Formato basado en [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/); versiones [SemVer](https://semver.org/lang/es/).

## [0.4.5] - 2026-12-12

### Añadido
- **Renombrar dispositivos vinculados** (superficial): podés ponerle un apodo a cada PC o teléfono guardado. Es solo para mostrar en tu equipo; el nombre real de Windows no cambia y por detrás se sigue usando el mismo. Vacío = vuelve al nombre original.
  - Windows: menú «⋯» de cada PC en Inicio → Renombrar; y botón «Renombrar» junto a «Revocar» en los dispositivos emparejados (Conexión).
  - Android: menú «⋮» de cada equipo → Renombrar.

## [0.4.4] - 2026-12-12

### Cambiado (Android)
- `dualscreen://view` elige la PC por su **nombre de Windows** (`name`) o por el nombre que tenga en DualScreen (`alias`), y conecta sin tocar nada. Si hay una sola PC vinculada, usa esa. Ya no se conecta a otra PC si no la encuentra: avisa.

## [0.4.3] - 2026-12-12

### Añadido (Android)
- Enlace `dualscreen://view?name=<PC>`: lo usa **Lucy Remota** («Lucy, mostrame la PC»). Conecta con esa PC vinculada (o con la más probable) y pasa la PC a modo espejo para ver y manejar su pantalla.

## [0.4.2] - 2026-12-11

### Corregido (Windows)
- El controlador de pantalla virtual ya **no pide actualizarse en cada versión**. La versión del controlador se sella con la fecha de compilación, así que cambiaba en cada release aunque el controlador fuera idéntico, y eso hacía aparecer siempre «Hay una versión nueva del controlador». Ahora, si el controlador funciona, se muestra como instalado y en funcionamiento; solo se ofrece repararlo cuando está realmente detenido o sin permiso. Queda un botón «Reinstalar» por si alguna vez se necesita a mano.

## [0.4.1] - 2026-12-11

### Añadido (Windows)
- **Configuración → Privacidad y acceso → «Ocultar aplicación»**: la app sigue funcionando pero desaparece del área de notificaciones, de la barra de tareas y de Alt+Tab. Para volver a verla, se ejecuta DualScreen.exe otra vez (no abre otra copia) o se presiona **Ctrl+Alt+Shift+D**.
- **«Activar servicio» (opcional)**: tarea programada que abre DualScreen al iniciar sesión y, si alguien lo cierra o lo mata desde el Administrador de tareas, vuelve a abrirse solo en menos de un minuto. Pide permiso de administrador una vez. No se disfraza: sigue viéndose como «DualScreen».

### Cambiado (Windows)
- El interruptor de **notificaciones** ahora es estricto: desactivado = ningún aviso de ningún tipo (ni de actualizaciones, ni de conexión, ni de nada).
- El controlador de pantalla virtual solo se avisa cuando está realmente detenido o sin permiso; una versión nueva que incluya un controlador más reciente ya no pide reinstalarlo en cada actualización.
- Reabrir el .exe portable solo muestra la instancia que ya está en ejecución (y ahora también restaura el icono del área de notificaciones).

## [0.4.0] - 2026-12-11

### Añadido (Windows)
- **Inicio → «Ver y controlar otra PC»**, como un escritorio remoto: las PCs vinculadas aparecen en tarjetas horizontales con su estado («Encendida · en tu red», «Encendida · por Internet», «Apagada o con DualScreen cerrado»). Un clic muestra la pantalla de esa PC en espejo y se controla desde acá (táctil, lápiz, mouse y teclado).
- «Usar código»: se elige el equipo de la red, se escribe el código de 6 dígitos de su Conexión y se conecta; queda guardado para el próximo clic, también desde otra red.
- La conexión como receptor también usa el relé por Internet cuando el equipo no está en la misma red.
- Menú «⋯» de cada tarjeta: usar como monitor (modo de esa PC), transmitir esta pantalla allá, No molestar, Olvidar.

### Cambiado (Windows)
- Los ajustes de «Esta PC como monitor» pasaron al final de **Conexión** («Usar este equipo como monitor de otra PC»).

### Protocolo
- `HELLO.view = "mirror"`: vista espejo solo para esa sesión.

## [0.3.9] - 2026-12-11

### Añadido (Android)
- Nuevo modo de control **«Solo ver»**: los toques no hacen nada en la PC, solo se ve la pantalla. Junto a «Táctil directo» y «Mouse (touchpad)».
- El modo de control **se guarda por PC** (para siempre, mientras la app esté instalada): por ejemplo táctil en una PC, mouse en otra y solo ver en una tercera. En Configuración queda el modo predeterminado para PCs nuevas.

### Cambiado (Windows)
- **Inicio** tiene dos secciones desplegables: «Esta PC comparte su pantalla» (estado y equipos a los que transmitir) y «Esta PC como monitor» (antes la pestaña «Usar como monitor»). Se recuerda cuáles están abiertas.
- Pestaña nueva **Rendimiento**: estadísticas de la transmisión y ajustes de prioridad, códec y bitrate (antes en Inicio y Pantalla).

## [0.3.8] - 2026-12-09

### Corregido (Android)
- Las PC vinculadas aparecían siempre como apagadas («fuera de la red») si el teléfono no estaba en su misma Wi‑Fi. Ahora el teléfono le pregunta al relé cuáles están encendidas: «Encendida · por Internet» o «Apagada o con DualScreen cerrado».

### Cambiado (Android)
- **Inicio** incluye la lista de equipos (se quitó la pestaña Equipos).
- Los gráficos de transmisión pasaron a la pestaña nueva **Rendimiento**.
- Se quitó la pestaña **Pantalla**; los ajustes de la PC siguen en el punto de ajustes mientras se ve la pantalla.

## [0.3.7] - 2026-12-09

### Añadido
- Conexión **por Internet** a través del relé DualScreen (Cloudflare Worker): el teléfono con datos móviles se conecta a la PC en otra red, sin abrir puertos, sin administrador y sin TURN. TLS de extremo a extremo; sala privada derivada del vínculo.
- Si el teléfono no ve a la PC en su red, prueba primero el relé.
- Por el relé el vídeo se limita a 8 Mbps / 60 fps para datos móviles.

## [0.3.6] - 2026-11-22

### Corregido
- No se podía desplazar (scroll) con el dedo dentro de DualScreen en pantallas táctiles: las listas y páginas ahora se mueven arrastrando con un dedo, sin necesidad de mouse.

## [0.3.5] - 2026-11-22

### Corregido
- No se veía el mouse de la PC en la notebook receptora al pasarlo al monitor extendido: el puntero se dibujaba en la notebook, y Windows lo oculta después de usar el táctil (más aún en modo carpa/tablet). Ahora el puntero de la PC viaja siempre dentro de la imagen, así se ve en cualquier receptor y en cualquier modo.
- Con la captura alternativa (Desktop Duplication) el puntero no aparecía en la imagen: ahora se dibuja (forma y posición reales, incluido el cursor de texto).

## [0.3.4] - 2026-11-22

### Añadido (Android)
- **Control: Táctil o Mouse (touchpad)** en el punto de ajustes y en Configuración. En modo mouse la pantalla del teléfono funciona como touchpad: el dedo mueve el puntero por toda la pantalla de la PC desde cualquier lado (con aceleración), tocar = clic, dos dedos = clic derecho, deslizar con dos dedos = desplazar, tocar y mantener = arrastrar.
- **Estirar la pantalla**: la imagen ocupa todo el teléfono sea cual sea la resolución en espejo o extendida.

### Cambiado
- Cerrar DualScreen desde Recientes en el teléfono deja de transmitir.

## [0.3.3] - 2026-11-22

### Cambiado
- **La pantalla del receptor tiene prioridad**: al conectarse o al recibir una transmisión queda por encima de todo y ya no se minimiza ni la tapan notificaciones, otras ventanas o el giro de pantalla. Solo se minimiza cuando vos usás la tecla Windows, Alt+Tab, Ctrl+Esc, Ctrl+Shift+Esc o Ctrl+Alt+Supr (y se cierra con Esc). Al recibir una transmisión con la notebook sin tocar, la ventana pasa adelante igual.
- **Convertibles (Lenovo Flex, Yoga…)**: en modo carpa, atril o tablet se anulan el teclado y el mouse/touchpad y funciona solo el táctil (se sale manteniendo 3 s la esquina superior izquierda). En modo notebook vuelven a funcionar al instante.

## [0.3.2] - 2026-11-22

### Corregido
- Transmitir desde una PC donde el servicio de captura de Windows está deshabilitado (error «0x80070422», típico tras programas de optimización) cortaba la conexión al instante. Ahora DualScreen usa la duplicación de escritorio de DirectX como alternativa automática.
- Si el codificador HEVC/AV1 por hardware no arranca, se usa H.264 en lugar de cortar.
- El táctil no respondía al tocar ventanas WPF (como la propia DualScreen) en la PC controlada: WPF ahora recibe el toque por WM_POINTER.

### Añadido
- Botón **Transmitir** también en «Usar como monitor → Equipos vinculados», cuando ese equipo está vinculado en los dos sentidos.

## [0.3.1] - 2026-11-22

### Añadido
- **Transmitir desde la PC** (Windows → Inicio → «Transmitir a un equipo», y en el menú del icono): la PC le pide a una notebook o PC vinculada que muestre su pantalla, y esa notebook la abre sola, sin tocarla. Solo necesita estar encendida con DualScreen abierto (conviene «Iniciar con Windows»). En el receptor se puede desactivar con «Permitir que las PCs vinculadas transmitan acá».

### Cambiado
- **App Android rediseñada como la de Windows**: mismos colores y estilo (azul noche y violeta, tarjetas y filas de ajustes) y las mismas secciones: Inicio (estado, botón Conectar y estadísticas en vivo), Equipos (las computadoras de la red, un toque para conectar sin código), Pantalla (modo extendida/espejo, monitor, resolución, frecuencia, calidad, prioridad, códec y bitrate, aplicados en la PC) y Configuración (sonido, estadísticas, actualizaciones). El panel de ajustes durante la transmisión usa las mismas filas.

## [0.3.0] - 2026-11-21

### Añadido
- **Android igual que Windows**: la pantalla principal lista las computadoras con DualScreen de la red por su nombre; un toque y se conecta, sin código (queda guardada). Nuevo diseño con tarjetas, botón circular «Iniciar» e interruptores.
- **Táctil y lápiz desde el teléfono**: el teléfono funciona como pantalla táctil de la PC (multitáctil y lápiz con presión).
- **Ajustes durante la transmisión** (teléfono): un punto casi invisible en el borde superior derecho abre el panel para cambiar entre pantalla extendida y espejo, elegir qué monitor ver en espejo, prioridad (latencia mínima / equilibrado / calidad), calidad, resolución, frecuencia y códec. Se aplican en la PC (son sus mismos ajustes de Windows).
- **Monitor a mostrar en modo espejo** cuando la PC tiene varios monitores (también en Windows → Pantalla).
- **Sonido de la PC** en el teléfono o en la notebook receptora (sin compresión, con muy poco retraso).
- **Cursor local** en la notebook receptora: el puntero se dibuja en el receptor con la forma real del de la PC y se mueve sin demora.
- **Latencia real medida** de captura a pantalla (sincronizando relojes), visible en Inicio, en el receptor y en las estadísticas del teléfono.
- **Reconexión automática** del receptor Windows si se corta el Wi‑Fi, y detección de conexiones colgadas en ambos lados.

### Mejorado
- La pantalla virtual se comporta como un monitor real: respeta la rotación, la escala (125 %, 150 %…) y la resolución que elijas en Configuración de Windows, ofrece la lista completa de resoluciones y la transmisión se adapta sola al cambiarlas.
- Menos latencia: búfer de envío TCP chico (sin colas ocultas), Wi‑Fi en modo streaming durante la transmisión (sin pausas de ahorro de energía ni escaneos), hilos críticos con prioridad multimedia, temporizador de 1 ms y prioridad alta en la GPU.
- Más nitidez: cuando la imagen queda quieta se refina automáticamente con el ancho de banda libre (texto más nítido sin sumar latencia).
- Cambiar calidad, prioridad o códec ya no desconecta y reconecta el monitor virtual.

## [0.2.9] - 2026-11-21

### Corregido
- Pantalla extendida (sigue «IddCxMonitorArrival devolvió 0xC000000D»): el EDID del monitor virtual no tenía la temporización detallada del modo preferido ni los límites de frecuencia, que Windows exige. Ahora es un EDID 1.4 completo (temporización CVT con borrado reducido y límites que cubren todos los modos). Si aun así Windows lo rechazara, el controlador crea el monitor sin EDID.
- Al actualizar el controlador se reinicia el dispositivo para cargar la versión nueva sin reiniciar Windows.

## [0.2.8] - 2026-11-21

### Corregido
- La pantalla táctil del receptor no hacía nada en la PC emisora: Windows rechazaba los toques inyectados («InjectTouchInput failed (87)») porque se marcaban como contacto principal. Corregido y verificado. Si algún equipo igual rechazara los toques, DualScreen pasa automáticamente a manejar el toque como mouse (tocar = clic, arrastrar = arrastrar).

## [0.2.7] - 2026-11-21

### Corregido
- Pantalla extendida: Windows rechazaba el monitor virtual («IddCxMonitorArrival devolvió 0xC000000D»). Los modos del monitor se describían con un divisor de sincronía vertical inválido (1 en lugar de 0). Corregido; actualizá el controlador.

## [0.2.6] - 2026-11-21

### Corregido
- Pantalla extendida: si Windows rechaza la lista de modos del monitor virtual («Win32 error 87»), DualScreen reintenta con un solo modo a 60 Hz antes de pasar a modo espejo.

### Añadido
- El controlador informa en qué paso falla la creación del monitor (y qué consultas hizo Windows); queda en el registro de DualScreen para diagnosticar.

## [0.2.5] - 2026-11-21

### Corregido
- La pantalla extendida no se usaba después de actualizar: seguía instalado el controlador anterior (el que fallaba) y Windows lo había detenido, así que DualScreen pasaba a modo espejo sin decir por qué. Ahora DualScreen detecta si el controlador instalado es más viejo que el incluido o está detenido, avisa al iniciar y muestra **Actualizar controlador** (Pantalla y Configuración). Al actualizar se reinicia el dispositivo y se borran los paquetes viejos del almacén de controladores.
- La desinstalación solo borra paquetes de DualScreen (antes podía tomar el nombre de un paquete vecino).

## [0.2.4] - 2026-11-21

### Corregido
- El controlador de pantalla virtual se cerraba al crear el monitor («Driver IOCTL 0x222004 failed (Win32 error 1291)») y la conexión se cortaba, con o sin código. Causa: el controlador volvía a bloquear su propio cerrojo cuando Windows le consultaba los modos durante la creación del monitor. Corregido.
- Si la pantalla extendida falla por cualquier motivo, la conexión ya no se corta: se pasa a modo espejo y se avisa.

## [0.2.3] - 2026-11-21

### Corregido
- Al conectarse un monitor (por ejemplo con «Iniciar» desde la notebook) la PC mostraba «Access to the path '\?
oot#display#…' is denied» y cortaba: el controlador solo dejaba usarlo a administradores. Ahora se instala con permisos para el usuario, y si falta ese permiso la transmisión sigue en modo espejo en lugar de fallar.
- Si el controlador ya estaba instalado, Configuración → Controlador muestra **Reparar** (un aviso de administrador) para corregir los permisos.

## [0.2.2] - 2026-11-21

### Añadido
- **Conectar sin código en la red local**: en *Usar como monitor* aparecen todos los equipos con DualScreen de la red con su nombre y, debajo, su IP; un clic (o «Conectar») y listo. Queda guardado para la próxima. Se puede desactivar en la PC emisora (Configuración → Red local); entonces se usa «Vincular con código».
- Opción **Iniciar minimizado** (junto a «Iniciar con Windows»): si se desactiva, la ventana se abre al arrancar.

### Cambiado
- Nuevo tema: azul noche con acento violeta, tarjetas más redondeadas, botones con sombra suave y estados en turquesa/coral.

## [0.2.1] - 2026-11-21

### Corregido
- «Instalar controlador» fallaba con «certificado de raíz no compatible con el proveedor de confianza». El instalador ahora agrega el certificado propio del controlador a los certificados de confianza del equipo (raíz y editores de confianza) antes de instalarlo. Como es un controlador de modo usuario (UMDF) no hace falta el modo de prueba y Secure Boot sigue activo. Al desinstalar se quita el certificado.

## [0.2.0] - 2026-11-21

### Añadido
- **Usar como monitor** (nueva sección en Windows): una PC o notebook con DualScreen puede ser el segundo monitor de otra PC. DualScreen es a la vez emisor y receptor.
- Vinculación con el código de 6 dígitos de la otra PC; queda guardada y después se inicia con **un clic** (también desde el menú del icono de notificaciones).
- Pantalla completa real, sin barras ni menús: decodificación por hardware (DXVA, H.264/HEVC) directa a la GPU, presentación inmediata con *flip* y *tearing* permitido, sin búfer intermedio.
- La pantalla táctil (multitáctil), el lápiz (presión, botón, borrador), el mouse y el teclado del receptor controlan la PC emisora.
- Salida solo por teclado: Esc / Alt+F4 cierran; tecla Windows, Alt+Tab, Ctrl+Esc o Ctrl+Shift+Esc muestran la barra de tareas y minimizan sin cortar la conexión. Los gestos táctiles desde los bordes están desactivados.
- Modo **No molestar**: desactiva todo el teclado; se sale manteniendo presionada 3 s la esquina superior izquierda, con Ctrl+Alt+Supr o desde la otra PC.
- La PC emisora se anuncia en la red local (solo envía, sin aviso del firewall) y se conecta al receptor; también funciona con la conexión directa o pidiendo la conexión por el broker MQTT.
- Configuración: «Anunciar este PC en la red local» y «Permitir control desde el monitor vinculado».

## [0.1.8] - 2026-11-19

### Corregido
- La actualización del PC fallaba y dejaba la app cerrada: el proceso anterior tardaba en terminar y el actualizador intentaba cerrar también su propio proceso. Ahora la app siempre termina en pocos segundos y el actualizador solo cierra la versión anterior.

## [0.1.7] - 2026-11-19

### Añadido
- Registro detallado de WebRTC (STUN/TURN/ICE) en el archivo de registro del PC para diagnosticar la conexión remota.

## [0.1.6] - 2026-11-19

### Añadido
- App Android: botón «Buscar actualizaciones» que descarga e instala la nueva versión desde la propia app.

### Cambiado
- La APK se firma siempre con la misma clave: desde esta versión las actualizaciones se instalan encima sin desinstalar.

## [0.1.5] - 2026-11-19

### Corregido
- El teléfono ya no repite los pasos en bucle: si el primer intento falla, muestra la causa.
- Candidatos ICE que llegaban antes que la oferta/respuesta se perdían; ahora se guardan y se aplican después.
- Más detalle de la conexión remota en el registro del PC.

## [0.1.4] - 2026-11-19

### Añadido
- Relé TURN de Cloudflare: la conexión desde otra red (datos móviles, CGNAT) funciona aunque la conexión directa sea imposible.

## [0.1.3] - 2026-11-18

### Añadido
- El teléfono muestra en qué paso de la conexión está (red local, conexión inversa, Internet).

## [0.1.2] - 2026-11-18

### Corregido
- El QR no transmitía la dirección de la conexión remota al teléfono (el teléfono descartaba las URL `mqtt+wss://`).

### Cambiado
- Conexión inversa: el PC se conecta al teléfono, así el firewall de Windows nunca bloquea la conexión y no hace falta ninguna regla ni permiso de administrador.
- DualScreen ya no pide permisos de administrador por sí solo: se quitó el botón de firewall, la escucha de conexiones entrantes viene desactivada (evita el aviso del firewall) y el actualizador ya no se eleva.

## [0.1.1] - 2026-11-18

### Corregido
- Si el controlador no está instalado, el modo extendido pasa automáticamente a modo espejo en lugar de fallar.
- Mensajes de error del teléfono con la causa concreta por cada dirección probada.
- El mensaje de error ya no aparece duplicado en la pantalla del teléfono.

### Añadido
- Conexión remota sin configurar nada: activada por defecto mediante un broker MQTT público para la señalización (WebRTC P2P directo).
- Botón y aviso para permitir DualScreen en el firewall de Windows (conexiones Wi‑Fi locales).

### Cambiado
- Las releases publican solo `DualScreen.exe` y `DualScreen.apk`; el hash y la firma del exe viajan en un comentario invisible de las notas.
- Las copias 0.1.0 no pueden autoactualizarse a este formato: descarga la siguiente versión manualmente una vez.

## [0.1.0] - 2026-11-18

### Añadido
- Aplicación de Windows portable (`DualScreen.exe`) con icono en la bandeja, panel estilo Windows 11 (Mica, modo oscuro) y menú contextual.
- Controlador de pantalla indirecta (IddCx) que crea un monitor real para el modo extendido.
- Modo espejo sin controlador.
- Captura con Windows.Graphics.Capture, conversión NV12 en GPU y codificación H.264/HEVC/AV1 por hardware (Media Foundation: NVENC, Quick Sync, AMF) con respaldo por software.
- Negociación de resoluciones, frecuencias (60–240 Hz) y códecs según las capacidades reales del teléfono.
- Bitrate adaptativo basado en retardo y reducción automática de FPS.
- Conexión LAN (TLS 1.2/1.3 con huella fijada) con descubrimiento UDP y emparejamiento por QR o código.
- Conexión remota por WebRTC (P2P + TURN) con servidor de señalización propio y ofertas firmadas.
- App Android (receptor a pantalla completa con MediaCodec en modo de baja latencia, servicio en primer plano, escáner QR).
- Actualizaciones automáticas desde GitHub Releases verificadas con SHA-256 y firma ECDSA, con actualizador independiente y reversión.
- Flujos de GitHub Actions para CI y publicación.
