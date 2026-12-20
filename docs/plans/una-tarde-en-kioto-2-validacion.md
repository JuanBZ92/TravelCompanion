# Una tarde en Kioto 2.0 · Validación de YUKU Free

[Lámina 07 y siete vistas de referencia](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH/?node-id=42-1992). La comparación de partida corresponde al APK 175. El usuario eligió acceder al armado por Viaje y el calendario de la ficha. Se conserva el mapa nativo, con su atribución y su contenido dinámico.

| ID | Flujo y comprobación | Implementación | Verificación | Android |
|---|---|---|---|---|
| V2.01 | Bienvenida. Conservar Fuji, principal cedro e ingreso PIN de texto. | OK | Inspección y XML | 01 en emulador |
| V2.02 | Explorar. Ciudad subrayada y filtros encima del mapa, activos en lino con borde cedro. Sin CTA inferior de armado. | OK | Enlaces y filtros | 02 y Tokyo, emulador y Samsung |
| V2.03 | Lugar gratuito. Flechas en extremos, calendario y mapa en el centro. Título, datos y descripción desplazables. | OK | Selección, duración y texto con dobles | 03 y regreso desde el calendario. Reseña extensa pendiente en catálogo |
| V2.04 | Con pase. Pin y pase, sin datos privados. Volver a gratis y abrir el pase. | OK | Pruebas de bloqueo y acciones | 04 y vuelta al mapa en los dos equipos. Pase abierto en AVD |
| V2.05 | PIN. Hoja lisa, tirador nogal, campo papel y recuperación de texto. Cancelar mantiene el contexto. | OK | Pruebas de ingreso y sesión | 05 desde bienvenida, cierre comprobado en emulador |
| V2.06 | Otra ciudad. Lista sobre Hoja, sin paisaje. Volver, seguir en la ciudad o elegir otra. | OK | Selección y recuentos en pruebas | 06 y permanecer en Osaka |
| V2.07 | Armado Free. Fechas, primera ciudad editable, alojamiento opcional y botón delineado para otra ciudad. | OK | BuilderSetup y campos nativos | 07. Cambiar se verificó en la 176 |
| V2.08 | Acceso al formulario desde Viaje y la ficha gratuita tras cancelar. | OK | Prueba del historial y cancelación | Viaje dos veces, cruz, doble Atrás y calendario en AVD |
| V2.09 | Mantener permisos, datos, foco, retorno y controles de 48 dp, con etiquetas ES y EN al tamaño actual. | OK | 64 claves ES/EN y parámetros cotejados | Objetivos y etiquetas medidos, sin lector de pantalla |
| V2.10 | Paleta local de Free y navegación. Comprobar cambio a modo pago. | OK | Inspección de recursos y restauración en Shell | AVD con PIN sintético. Se recuperaron Cuenta y el mapa de pago |
| V2.11 | Mostrar gratuitos y bloqueados simultáneamente al abrir el mapa y cambiar de ciudad. Permitir quitar el filtro. Los candados sólo dan acceso al pase y nunca revelan datos del lugar. | OK | Pruebas de selección, filtros y superposición | Recorrido mixto y ficha bloqueada en los dos equipos |

## Resultado

Las siete vistas de Kioto 2.0 se recorrieron en Android al 100 % en español e inglés. El Samsung quedó con la beta 179. La verificación física se centró en el mapa mixto y ambas fichas. El recorrido completo, el cambio de sesión y las pruebas sin red se realizaron en el emulador. La validación en iOS es parcial y se limita a la compilación administrada.

## Alcance

Punto de partida local en `main` sobre `2d0ac8c4df33531e53d72be65dd4b6c4c177beb6`, con cambios previos. Los manifiestos de `artifacts/kyoto-free/v2initial/` y de `final175/` coinciden para las fuentes, los parches y el índice. La revisión de Figma se hizo en modo de lectura. El plano ilustrativo de Kioto se resuelve con el mapa nativo. Ciudades, disponibilidad, direcciones y fechas provienen del flujo real. La posición dentro de la lista se conserva como ayuda accesible en las flechas. La opción de contacto aparece sólo con un enlace autorizado.

Se respetó la indicación de omitir el 150 % en esta ronda. No se modificaron ajustes de visualización del teléfono. Sin biometría, TalkBack, ventas, envíos ni cambios de backend. Se usa el servicio de beta y datos sintéticos.

## Referencia y diferencias con la versión anterior

- El fondo sigue siendo Hoja `#FFFAF2`. Se redujeron los fondos de color en acciones secundarias. Los textos de lectura usan Cacao `#684E3D` y los encabezados Tinta `#412E24`. Cedro `#8C6250` marca la acción principal, la ciudad y el borde del filtro seleccionado sobre Lino `#EFE1CF`. Tiradores en Nogal `#776255`, detalles en Bronce `#7E6643` y líneas de formulario `#AE8F71`. Pestañas activas `#84472F` e inactivas `#695649` en la barra nativa.
- Los iconos de las fichas se importaron de las capas de acciones de 42:2036 y 42:2064. Se mantienen los nombres del recurso para calendario, destino, volver a gratis y pase. Sólo la bienvenida conserva el paisaje. Las opciones de beta permanecen accesibles en la bienvenida.
- En la 175 se reprodujo el retorno involuntario al formulario vacío desde la pestaña Viaje, tanto con Atrás como con la cruz. En Free sin viaje, el formulario se presenta ahora sobre el mapa. El calendario de la ficha conserva su destino. En viajes activos y en modo de pago se conserva el recorrido correspondiente.

## Pruebas y correcciones

- En la 176 se probaron en emulador las siete vistas en ES al 100 %. Tras cerrar el armado desde Viaje tanto con Atrás como con la cruz, se volvió al mapa y se pudo abrir de nuevo. El campo «Cambiar» recuperó el foco y permitió reemplazar Tokyo por Kyoto. Cancelar desde el calendario volvió a la ficha de origen. Se verificaron «Ya tengo un pase», el regreso a la ficha y el acceso a los lugares gratis. Evidencias con prefijo `k176es-`. En el Samsung se actualizó la 168 en sitio y se comprobó la 176 por SHA-256. Se probó la bienvenida y la apertura y cancelación del PIN. Al iniciar Free el dispositivo recuperó su itinerario de prueba. Se verificaron la pestaña Mapa y la ficha gratuita.
- La 176 todavía guardaba la pestaña vacía en el historial. Tras regresar al mapa, un segundo Atrás podía volver al armado. La 177 excluye esa visita mientras no hay viaje. Regresión `Cancelling_Free_setup_does_not_leave_a_trip_tab_that_reopens_the_modal`. Se comprobó el doble Atrás en Android, captura `k177es-back.png`.
- Con la 178 en el Samsung se contaron 2 puntos gratis y 2 grupos con 64 lugares con pase en Tokyo. En Kyoto se contaron 2 puntos gratis y 1 grupo de 63. Se probó el cambio de lugar y se abrió un punto bloqueado desde el mapa mixto. En la ficha se comprobaron las dos acciones de pase sin título del catálogo, alta de itinerario ni salida a Google Maps. Los cuatro controles de cada ficha se midieron en 180 × 180 px a 600 dpi, equivalentes a 48 × 48 dp. Se volvió al filtro Gratis y, con el segundo toque, al mapa mixto. La insignia de 63 se superponía a los anclajes libres. Además, el cambio de cámara sólo recalculaba grupos en el filtro de pase.
- El usuario aclaró que el mapa debe mostrar los dos tipos de puntos al abrir cada ciudad. Esta decisión reemplaza el filtro inicial de K2.2 y la vista de ejemplo con un solo filtro activo. En la 178 se cambió la selección inicial, se hizo reversible cada filtro y se conservaron las flechas dentro del mismo tipo de acceso. El toque en un grupo amplía para elegir. Un candado individual abre únicamente la ficha 04, «Una parada con pase». Los dos iconos permiten aislar los lugares gratis o entrar a Pase Japón. Ningún toque en el candado inicia compra, abre Maps o agrega al viaje.
- Se conservaron las pruebas de respuestas tardías, acceso revocado y datos restringidos incoherentes. La nueva prueba `Mixed_map_restores_both_types_on_second_tap_and_on_city_change` cubre el mapa inicial, ambos filtros, volver a ambos grupos sin descarga adicional, cambiar de ciudad, alternar de gratuito a bloqueado sin arrastrar datos y volver a gratuitos.


- La 179 extiende el recálculo de grupos al mapa mixto. El dibujo del contador elige entre anclaje por encima o por debajo según la superposición vertical con los gratuitos cercanos, manteniendo el punto geográfico real. La prueba `Mixed_map_moves_only_the_badge_and_restores_its_anchor_when_zoom_separates_the_stops` cubre el acercamiento y la restauración sin filtro mixto.

## Pruebas automatizadas del candidato

Huella SHA-256 de `c179/sources.sha256` para el cliente, Shared, pruebas y arneses, incluyendo fuentes locales sin preparar, `F50A779B92FCBA334E26B056874C317F72BBA8F597A58A90ABAF8390B59CCC4F`. Los registros locales están en `artifacts/kyoto-free/`.

- `dotnet test tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj -c Release --verbosity minimal`, con salidas en `logic/`. Pasaron 361/361 focalizadas y 1244/1244 en el total, sin omisiones. El filtro cubre FreeMap, BuilderSetup, BetaTextPreview, Login, Paywall, Schedule y JournalAndNavigation. Los subconjuntos no se suman. Registros `c179-focus.trx` y `c179-full.trx`.
- `dotnet build src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj -f net10.0-ios -c Release -t:Compile --no-restore -p:ArchiveOnBuild=false -p:BuildIpa=false`. Compilación administrada de iOS en Windows sin errores ni avisos. Registro `ios-compile179.log`. No se ejecutó en iPhone ni se generó un IPA.

- `dotnet build src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj -f net10.0-android -c Release --no-restore --verbosity minimal --artifacts-path artifacts/kyoto-free/release2 -p:TravelCompanionBeta=true -p:TravelCompanionBetaApiBaseUrl=https://travelcompanion-beta.onrender.com -p:AndroidPackageFormats=apk -p:ApplicationVersion=179 -p:_DisableParallelAot=true -p:Deterministic=true`. Restauración previa de móvil para Android y Shared por separado usando la caché local, sin auditoría de red. Cero errores y 244 avisos XC0025 de enlaces con Source. Las pruebas lógicas por sí solas no cubren la vista MAUI.
- Artefacto de beta `release2/bin/TravelCompanion.Mobile/release_net10.0-android/com.yuku.travelcompanion.beta-Signed.apk`. Versión 179, 42.119.324 bytes. Firmas v1, v2 y v3 comprobadas con apksigner. Misma firma que la beta 168. SHA-256 `DCCABEAD26AC6C2EF02D727F83B035887EA076F66A29B525B35DCFE9D794D195`, cotejado en disco, en el Samsung y en el AVD. Incluye las cuatro acciones procedentes de Figma. 106 bibliotecas AOT por arquitectura arm64-v8a y x86_64.

## Android con la 179 al 100 %

Se autorizó actualizar la beta en el Samsung y probar el mapa. Se usó `adb install --no-incremental -r` en la beta aislada sin desinstalar ni borrar datos del teléfono. Versiones físicas en esta sesión, 168 → 176 → 178 → 179. La 177 sólo se instaló en el emulador. En el teléfono se usó la jerarquía de controles de YUKU. Las capturas son del emulador con datos de prueba.

| Ciudad | Pines gratis | Lugares con pase | Grupos al abrir | Samsung, separación vertical mínima entre contador y pines gratis |
|---|---:|---:|---:|---:|
| Tokyo | 2 | 64 | 32 + 32 | 13 px |
| Kyoto | 2 | 63 | 63 | 13 px |

Mediciones a 1440 × 3120 y 600 dpi, con el encuadre inicial y la orientación encontrada. Se compararon los rectángulos nativos de puntos y grupos en pantalla. El área compartida por los contadores y los puntos libres fue 0 px² en ambos casos. Esto cubre las posiciones observadas. No se garantiza ausencia de superposición en todas las ubicaciones, inclinaciones o niveles de zoom.

### Acciones en el Samsung

En Kyoto, pulsar la flecha pasó de Gion a Kawaramachi. Tras volver a la vista mixta se amplió el grupo para llegar a un punto. En una ampliación intermedia el guion encontró el centro de un marcador fuera de la zona prevista y se detuvo. Se volvió a consultar la jerarquía y se eligió el nodo visible «Contenido YUKU». La ficha 04 mostró «Una parada con pase», «Ver 2 lugares gratis» y «Ya tengo un pase». Se verificó que el título del catálogo y los comandos para agregar al itinerario y salir a Google Maps estaban ausentes de la ficha. Las flechas y las dos acciones de 03 y 04 ocuparon 180 × 180 px cada una. Se pulsó el pin de volver a gratis y se comprobó que desaparecieron los grupos restringidos. Al tocar otra vez «2 gratis» se recuperaron los 2 gratuitos y el grupo con 63, sin entrar al pase ni modificar el viaje del dispositivo.

### Capturas locales de Android

En el emulador Android 36 de 1080 × 2400 a 420 dpi se usaron los prefijos `k179es-` y `k179en-`. Las etiquetas de ciudad, los totales y el texto son del catálogo sintético. Se conservó la atribución cartográfica real. La barra del sistema aparece recortada en el borde superior de algunas capturas del AVD. La aplicación no dibuja los iconos del sistema.

| Archivo tras el prefijo | Alcance |
|---|---|
| `01.png`, `05.png`, `07.png` | Bienvenida, hoja de PIN vacía y fechas sin ciudad predeterminada. |
| `Tokyo.png`, `02.png` | Mapa mixto de Tokyo y Kyoto, filtros superiores y contadores de grupo. |
| `03.png`, `back-calendar.png` | Lugar gratuito y regreso tras cancelar el armado. |
| `cluster.png`, `04.png`, `pass.png` | Acercamiento, selección sin detalles del lugar y pestaña de pase. |
| `06.png`, `stay.png` | Lista de ciudades y permanencia en Osaka. |
| `journey.png`, `back.png` | Sólo ES. Entrada desde Viaje y verificación del segundo Atrás. |

### Sesión, red y cierre

Se verificó en el emulador que elegir sólo «Con pase» y volver a tocarlo recupera los gratuitos. Al pasar por Diario sin conexión se mantuvo el mapa mixto de Kyoto con la fecha de la copia guardada. Tras restaurar la red, un PIN sintético activó las pestañas de pago y los puntos del viaje sin cabecera de Free. Capturas `k179en-lockedFilter.png`, `k179en-offline.png`, `k179en-paid.png`. Se comprobó que la conectividad del emulador quedó restablecida antes de retirar el AVD temporal.

El catálogo de prueba no contiene una reseña extensa diferenciada para esas dos galerías. Se verificaron la omisión de texto repetido, la lógica de descripciones largas y la disposición de la ficha. Falta observar una reseña extensa en pantalla. El 150 % quedó expresamente fuera de la ronda. Sin pruebas de lector de pantalla ni validación de ejecución en iOS. Se utilizó la tipografía serif de plataforma del proyecto. Las fechas, las etiquetas de las ciudades del catálogo, el mapa y la barra nativa conservan sus diferencias respecto de la maqueta.

Se cotejó el índice con `v2initial/` y las fuentes con `c179/`. Las comprobaciones de diff preparado y de trabajo terminaron sin errores. Frente a la base local se modificaron 25 archivos de código, recursos o pruebas y se agregó la adaptación Android de los campos, además de este registro. Sin commits, push, cambios en Figma ni despliegue de servicios.
