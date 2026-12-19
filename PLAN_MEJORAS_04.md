# Beta interna de Android · Plan de preparación y validación

17 de diciembre de 2026 · Base de partida `813c834ecbf97aa777280f90e3c896311c3615ee` · **Propuesto para el próximo goal. Todos los criterios empiezan pendientes.**

**Objetivo.** Una persona instala la app, explora Free sin crear una cuenta, abre con el PIN de una suscripción simulada, prepara su viaje por Japón y recupera lo guardado durante el viaje. Tiene que poder completar el recorrido sin ayuda del equipo, también con ubicación denegada o una interrupción de red.

**Decisión al terminar.** Informar por separado si se puede probar con una API local, si se puede distribuir el APK a probadores internos por HTTPS y si se comprobó la búsqueda real de Google Places. La app aún no salió al mercado. No hay usuarios reales ni versiones publicadas que migrar. Los resultados de la [ronda 03](VERIFICACION_03.md) son antecedentes para elegir regresiones. Cada candidato necesita evidencia propia.

**Primera acción.** Reproducir el viaje de referencia y reservar el Android físico para L-80.b. De los 36 criterios, MAP-01 y MAP-02 retoman los pines pendientes, LOC-01 y LOC-02 la solicitud repetida de ubicación, TRA-01 a TRA-03 el problema del traslado y UX-01 la ficha en inglés. Antes de programar contra Render, confirmar que hay una instancia y una base exclusivas para beta.

## 1. Orden de ejecución

P0 bloquea la modalidad indicada. P1 se exige para dar por terminada la experiencia de la beta. P2 queda para después. Empezar por B04-01 y reservar temprano el Android físico y el entorno de mapas. Ante una dependencia externa, seguir con los lotes independientes.

| Orden | Lote | Prioridad y efecto | Depende de | Resultado esperado |
|---|---|---|---|---|
| 1 | B04-01 · Entorno, datos y accesos | P0 para cualquier prueba | Base 03 | Dos titulares aislados, catálogo controlado y referencia de rendimiento. |
| 2 | B04-02 · Mapa Free y ubicación | P0 para L-80.b, P1 para la solicitud repetida | 01, mapas autorizados para la parte visual | Pines utilizables sobre el mapa real. Agenda accesible sin ubicación. |
| 3 | B04-03 · Búsqueda y proveedores | P0 para ofrecer búsqueda externa | 01, 07 para la comprobación real remota | Catálogo primero, llamadas externas acotadas y origen persistente. |
| 4 | B04-04 · Traslados y ficha bilingüe | P1 para la experiencia de viaje | 01 | Horarios y recomendaciones compatibles con la ciudad de llegada. |
| 5 | B04-05 · Viajes de 7, 14 y 21 días | P0 para el recorrido completo | 01, 03 con doble, 04 | Tres viajes recuperables de principio a fin, con varias semanas y cambios. |
| 6 | B04-06 · Fallos, aislamiento y rendimiento | P0 para integridad y estabilidad, P1 para tiempos | 05 | Reintento seguro, consulta sin red y mediciones comparables. |
| 7 | B04-07 · Candidato HTTPS y CI | P0 para distribuir fuera del equipo local | 01 para diseñar el perfil, 02–06 locales para promoverlo | APK y API identificados, sin cobros ni envíos, con reversión preparada. |
| 8 | B04-08 · Prueba independiente y cierre | P0 para habilitar la beta remota | 07 y controles externos aplicables | Recorridos repetidos contra el candidato exacto, decisión y pendientes. |

El trabajo de perfil HTTPS puede empezar en paralelo con 02–06. La comprobación de Places real y la repetición final en Android se hacen tras preparar el entorno autorizado. Conservar los códigos de [PAGO-01 a PAGO-15 y L-80](PLAN_MEJORAS_03.md) como referencias de regresión.

## 2. Criterios de aceptación por lote

Cada fila tiene un ID estable. Antes del primer cambio de producto, copiar las filas a la matriz de seguimiento de `VERIFICACION_04.md` y agregar columnas de implementación, automatización, Android, evidencia y bloqueo. Registrar comandos, resultados y decisiones en `IMPLEMENTACION_04.md`. Usar [el procedimiento del repositorio](docs/plan-completion.md). El validador específico de uso diario no cubre automáticamente esta matriz.

### B04-01 · Entorno, datos y accesos

| ID | Flujo y condición de aceptación | Cómo comprobarlo |
|---|---|---|
| ENT-01 | El APK local `.review` conserva loopback, sin redirecciones externas. API interna, PostgreSQL descartable y datos sintéticos. Compras, envíos, IA y proveedores reales apagados. | Revisar [arranque móvil](src/TravelCompanion.Mobile/MauiProgram.cs#L79) y [API](src/TravelCompanion.Api/Program.cs#L20), ejecutar `--check-launch`, probar rechazo de un host remoto y de operaciones comerciales. |
| ENT-02 | Disponer de Free sin cuenta, un PIN activo por escenario y otro titular de control. Preparar lectura, expiración y revocación. Ningún acceso depende de la longitud del PIN. | Desde la instalación limpia y desde HTTP, comprobar capacidades, titular y viaje. Registrar alias, nunca PIN, tokens, ubicaciones personales ni datos de pago. PAGO-01, 02, 10 y 11. |
| ENT-03 | Datos reproducibles en Asia/Tokyo. Cada tramo tiene hotel y dirección propios. Mantener el [catálogo de pruebas](src/TravelCompanion.Api/Services/InternalTestProviders.cs#L5) de 0, 3 y 123 lugares según el caso. Osaka queda vacía en el conjunto original. Preparar además un conjunto separado con barrios, distancias, restaurantes y alternativas válidas en las tres ciudades. | Versionar los datos sintéticos y enumerar IDs, coordenadas, categoría, ciudad y acceso esperados. Conservar un caso sin coincidencia y uno con nombre repetido. Restablecer la base entre viajes. |
| ENT-04 | Existe una referencia medible antes de modificar el comportamiento. | Ejecutar V7 y V21 sobre la base 03 con la misma máquina, datos equivalentes, versión Release y procedimiento de MED-01. Si algún caso falla, guardar la reproducción antes de corregir. |

### B04-02 · Mapa Free y ubicación

El pendiente [L-80.b](VERIFICACION_03.md) requiere cartografía visible. El SDK de Maps dibuja el mapa. Google Places resuelve búsquedas. Habilitar el primero no exige habilitar el segundo.

| ID | Flujo y condición de aceptación | Cómo comprobarlo |
|---|---|---|
| MAP-01 | Con paquete y firma admitidos por Maps, ubicación denegada y mapas cargados, tocar directamente un marcador libre y otro restringido. La ficha coincide, el nombre privado sigue oculto y el panel deja visible el marcador activo. | Android físico en ES y EN, texto 100 % y 150 %. Capturar las cuatro combinaciones con mapa, selección y ficha. La selección por categoría y un fondo vacío dejan este control pendiente. |
| MAP-02 | Cambiar de ciudad, volver, navegar con flechas y cerrar. La selección dorada y los símbolos recuperan su estado. Si hay superposición se prioriza el gratuito. Se ven la acción de 30 minutos y la salida por PIN. | Repetir [FM-01 a FM-04](docs/plans/free-map-pins.md) con lugares contiguos, ciudad sin gratuitos, ciudad vacía y recuperación. Verificar que cambiar PIN cinco veces, con doble toque, Atrás y una salida sin red, conserva el proceso y no devuelve una sesión privada. L-80.a. |
| LOC-01 | Tras denegar ubicación, abrir agenda, cambiar pestañas, volver del segundo plano y reiniciar sin otro diálogo automático. Agenda, búsqueda por ciudad y planificación siguen disponibles. | Instrumentar solicitudes en [LocationService](src/TravelCompanion.Mobile/Services/LocationService.cs#L35) y llamadas desde [ScheduleViewModel](src/TravelCompanion.Mobile/ViewModels/ScheduleViewModel.cs#L1711). Registrar conteos antes y después, incluido acceso concurrente. |
| LOC-02 | Solo una acción explícita que necesita ubicación puede volver a solicitarla. Si Android impide insistir, ofrecer una salida y acceso voluntario a ajustes. | Probar permiso concedido, denegado, revocado y ubicación del sistema no disponible en un entorno de prueba. Verificar ES y EN sin capturar coordenadas personales. |

### B04-03 · Catálogo y Google Places

| ID | Flujo y condición de aceptación | Cómo comprobarlo |
|---|---|---|
| BUS-01 | Mapa, editor y hoteles buscan primero en el catálogo autorizado. Una coincidencia de Tokio basta aunque Kioto esté vacía. Una excepción del catálogo no equivale a cero resultados confirmados. | Caché fría y caliente, dos ciudades y permiso denegado. Contador del proveedor en cero si hay coincidencia, falta permiso o no se pudo verificar el catálogo. Guardar y releer el ID YUKU. PAGO-06 y 12. |
| BUS-02 | Con búsqueda manual sin coincidencias y permiso vigente se consulta el doble de Places. Se conserva ciudad, origen e ID al seleccionar y recargar. Una respuesta tardía no modifica otro texto, viaje ni titular. | Repetir [autocompletado](tests/TravelCompanion.Api.Tests/BuilderSetupEndpointTests.Autocomplete.cs) y [pruebas móviles](tests/TravelCompanion.Mobile.Tests/PlaceAutocompleteTests.cs). Probar duplicados, vacío, error, cancelación, límites y alta manual. Sin detalles de lugares no seleccionados. |
| BUS-03 | Generar, reemplazar, descartar y aplicar el plan automático usa exclusivamente YUKU, incluso con oferta escasa o nula. | Contador de Places en cero en todos los viajes. Comparar IDs con catálogo y permisos. Mostrar huecos sin inventar lugares. PAGO-15.a. |
| BUS-04 | Antes de ofrecer Places real, verificar una búsqueda manual autorizada en el entorno beta, la selección y la recuperación del lugar. | Requiere autorización de consumo, límite acordado, credencial restringida en el backend y corte operativo. Registrar solicitudes por operación y gasto disponible sin secretos. Repetir una consulta con coincidencia YUKU y comprobar cero llamadas externas en esa consulta. Apagar el proveedor al finalizar. Sin autorización, mantenerlo apagado y declarar pendiente la modalidad con Places. PAGO-07. |

### B04-04 · Traslados y ficha bilingüe

| ID | Flujo y condición de aceptación | Cómo comprobarlo |
|---|---|---|
| TRA-01 | El usuario puede indicar explícitamente origen, destino y hora de llegada del traslado en el día compartido. Conservar los datos al editar, descargar, reinstalar y volver a entrar. Validar fechas y ciudades en el servidor. | Seguir editor, [contrato actual](src/TravelCompanion.Shared/Dtos/ItineraryBuilderDtos.cs#L39), API, persistencia y agenda. Reutilizar ciudad, hora y duración actuales donde alcancen. Si hace falta un campo opcional, cubrir su persistencia y migración. No inferir el destino del título de un evento. |
| TRA-02 | Para el tren Tokio–Kioto de 09:00 a 11:15 se conserva la mañana ocupada. Una propuesta posterior a la llegada solo admite Kioto. Antes de salir solo admite Tokio. Si faltan opciones se explica el hueco. | Regresión del día 13 de la ronda 03. Probar también salida por la tarde, reemplazo y aplicación tras modificar el tren. Rechazar una propuesta obsoleta. La base del día compartido es la de llegada. |
| TRA-03 | Al mover o quitar el traslado se recalculan las restricciones sin eliminar reservas. Un evento común sin destino no impone una llegada ficticia. | Comparar generación y reemplazo en [DayPlanService](src/TravelCompanion.Api/Services/DayPlanService.cs) y [resolución de ciudades](src/TravelCompanion.Api/Services/TravelChatService.DayPlans.cs#L117). Probar horas de Japón desde un dispositivo en otro huso y vista previa sin emitir avisos. PAGO-05. |
| UX-01 | La ficha secundaria en inglés ya no muestra «EVENTO» ni «Direccion no disponible». En español se ve «Dirección no disponible». Se conservan los nombres y notas del viajero. | Revisar tipo, [AddressText](src/TravelCompanion.Mobile/ViewModels/ScheduleItemDetailViewModel.cs#L144), mapa y ficha con y sin dirección en ES y EN. Cubrir recursos y textos accesibles con pruebas. |
| UX-02 | Acceso, bases, editor, propuesta, ficha y mapa permiten completar y cancelar con teclado, textos largos, carga, vacío, error y reintento. | Android Release en ambos idiomas y escalas. Controles de al menos 48 dp, desplazamiento y acción principal visible. Mantener los recursos editoriales existentes. PAGO-14. |

### B04-05 · Tres viajes completos

Fechas propuestas de 2027, inclusivas. D1 significa el día de inicio. Cada intervalo de ciudad incluye el día compartido con la siguiente. Contarlo una sola vez. Si las fechas ya pasaron al ejecutar el goal, desplazar todo el conjunto y registrar las fechas efectivas. Usar cuentas sintéticas distintas y preparar cada viaje desde cero en la interfaz.

| Viaje | Calendario y hoteles sintéticos | Reservas y cambios clave | Ventanas de generación |
|---|---|---|---|
| V7 · Primer viaje | 10–16 de mayo. Tokio D1–7, Sakura QA. | Visita flexible, cena fija D3 a las 19:00 y actividad de catálogo. Renombrar el hotel sin perder la dirección. | D1–7 |
| V14 · Varias bases | 1–14 de junio. Tokio D1–5, Sakura QA. Kioto D5–10, Kamo QA. Osaka D10–14, Namba QA. | D5 tren Tokio–Kioto 09:00–11:15. D10 tren Kioto–Osaka 15:00–15:45. Cambiar hotel, horario y una sugerencia. | D1–7 y D8–14 |
| V21 · Uso prolongado | 1–21 de julio. Tokio D1–8, Sakura QA. Kioto D8–15, Kamo QA. Osaka D15–18, Namba QA. Tokio D18–21, Ueno QA. | D8 y D15 traslados al cambiar de semana. D18 regreso a Tokio con otra base. D20 reserva fija. Interrumpir descarga, editar, reconectar y recuperar en otra instalación. | D1–7, D8–14 y D15–21 |

[El planificador pago](src/TravelCompanion.Api/Services/DayPlanService.cs#L36) acepta 1, 3, 5 o 7 días por propuesta. [La configuración](src/TravelCompanion.Api/Services/BuilderTripService.cs#L261) admite el viaje completo. No ampliar la duración de una propuesta para ejecutar estas pruebas. Para cada ventana nueva usar otra operación y la revisión vigente. Al repetir exactamente el mismo intento conservar su clave. Verificar los consumos con la cuota efectiva del entorno.

| ID | Flujo y condición de aceptación | Cómo comprobarlo |
|---|---|---|
| VIA-01 | En V7, V14 y V21 entrar desde Free por PIN, configurar fechas, ciudades, direcciones y hoteles, crear reservas y reabrir el viaje. | Tres ejecuciones independientes en Android y casos HTTP equivalentes. Comparar fechas únicas, ciudades, hoteles por día, IDs, titulares y revisión con una segunda sesión. Rechazar huecos, solapamiento de varios días y recortes destructivos. PAGO-02, 03, 04 y 09. |
| VIA-02 | V7 tiene siete fechas y una sola base. Se puede generar, reemplazar, descartar, volver a generar y aceptar solo una idea. | Comparar agenda y revisión antes y después de descartar. Al aceptar aparece exactamente el ID elegido una vez, junto con la cena y la visita. Confirmar dirección tras cambiar el nombre del hotel. |
| VIA-03 | V14 tiene catorce fechas, tres bases y dos traslados. Aplicar la segunda semana conserva la primera. El D5 y D10 muestran el hotel de llegada. | Abrir D7 y D8 tras cada cambio. Comprobar el origen y destino de las sugerencias antes y después del traslado. Repetir Osaka vacía y con oferta. Los huecos por falta de oferta se conservan sin recurrir a Google. |
| VIA-04 | V21 tiene veintiuna fechas. D8 y D15 pertenecen a la ventana que empieza ese día. Desde D18 se usa Ueno QA sin cambiar la primera estancia de Tokio. | Aplicar una selección de cada semana. Comparar los límites D7/8, D14/15, D18 y D21. Cerrar y abrir entre ventanas. Mover una reserva y confirmar que las semanas ajenas al cambio mantienen sus elementos. |
| VIA-05 | Cada propuesta respeta las ciudades aplicables, las reservas fijas, las preferencias y el ritmo. Cada día explica cuatro franjas mediante sugerencias o huecos. No se repiten paradas ya elegidas sin intervención del viajero. | Para todas las ventanas cotejar el catálogo permitido, comprobar ausencia de choques y revisar la secuencia geográfica con datos conocidos. Documentar todo salto inviable. Los conteos de 26 o 27 ideas de la ronda 03 no son un objetivo. PAGO-15.b y 15.c. |

### B04-06 · Fallos, aislamiento y rendimiento

| ID | Flujo y condición de aceptación | Cómo comprobarlo |
|---|---|---|
| INT-01 | Si el servidor confirma una reserva o selección y se pierde la respuesta, el reintento devuelve el mismo resultado. Sin altas, revisiones ni consumos duplicados. | PostgreSQL real descartable. Descartar el acuse después de confirmar, reiniciar el cliente y repetir con la misma clave. Comparar IDs, filas, revisión y cuota. Probar doble toque y rechazo de reutilización con otro contenido. PAGO-08. |
| INT-02 | Cancelar antes del envío no escribe. Ante edición concurrente o una propuesta desactualizada se comunica el conflicto y se puede recargar sin sobrescribir la edición válida. | Dos sesiones sobre V14. Modificar el tren mientras se genera o reemplaza una idea, intentar aplicar la propuesta antigua, recargar y volver a generar. |
| INT-03 | Una descarga interrumpida de V21 queda pendiente. Tras completar y cortar el acceso a la API, se consultan las tres semanas, trenes y hoteles. | Probar en Android con un corte efectivo, incluida cualquier conexión abierta. Reanudar y abrir días no visitados desde la descarga. Verificar que la consulta no requiere respuestas de red. No exigir cartografía sin conexión. PAGO-13.a. |
| INT-04 | Una escritura durante el corte conserva lo escrito y muestra su estado real. Reconectar y reintentar crea una sola reserva. | Captura del error, lectura independiente antes y después y conteo de altas. Distinguir este caso del acuse perdido en INT-01. PAGO-13.b. |
| INT-05 | Después de cambiar titular o viaje, los datos de A no aparecen en B. La sesión vencida, de solo lectura o con revocación conocida no puede editar ni aplicar propuestas, incluso con caché. | Alternar titulares y viajes, cerrar sesión, usar Atrás, reanudar y recibir respuestas tardías. Revocar entre apertura y confirmación. Verificar interfaz, API y persistencia. El acceso Free conserva su propio alcance. |
| MED-01 | Comparar V7 y V21 en la misma configuración con cinco repeticiones por escenario y candidato. | Medir arranque frío hasta agenda utilizable, cambio de día en caliente, generación semanal, descarga completa y reapertura sin red. Registrar valores individuales, mediana, máximo, solicitudes, bytes y memoria antes y después de diez cambios de día. Separar local de HTTPS. |
| MED-02 | Ningún cierre inesperado, bloqueo de interfaz, bucle de solicitudes o crecimiento sostenido de páginas retenidas. | Revisar registros, trazas y memoria tras repetir el recorrido. Como umbral de investigación propuesto, repetir toda mediana más de 20 % peor que su referencia comparable. Si persiste, documentar causa e impacto y corregir si impide una tarea. No asignar una mejora numérica sin medición. |

### B04-07 · Preparar el candidato remoto

El [APK de revisión](src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj#L29) rechaza un backend remoto. El modo interno de la API apaga Places y solo admite una base local. La [declaración de Render](render.yaml) no acredita la configuración efectiva. Mantener estas restricciones y preparar una variante de beta solo para el entorno autorizado.

| ID | Flujo y condición de aceptación | Cómo comprobarlo |
|---|---|---|
| REL-01 | El APK beta Release usa únicamente el host HTTPS de prueba acordado. La API y la base de datos están aisladas, con PIN sintéticos. Tienda, compras, callbacks comerciales, correo, avisos reales y servicios no necesarios quedan apagados. | Revisar [resolución de URL](src/TravelCompanion.Mobile/Services/ApiEndpointResolver.cs), firma, paquete, configuración efectiva, llamadas salientes y controles del servidor. Probar host incorrecto y rechazo de compras por HTTP. Ningún secreto de servidor dentro del APK. Repetir ENT-01. |
| REL-02 | La revisión exacta que se propone distribuir supera las suites de API, Mobile y Shared, PostgreSQL, compilación del Worker y del Android Release beta. | Guardar salidas, resultados y motivos de cada omisión. Verificar AOT, trimming y firma del APK instalado. Para cambios de esquema revisar migración, datos existentes de prueba y script idempotente. |
| REL-03 | Para publicar la API hay evidencia de CI satisfactoria del mismo SHA y artefacto `validated-release` con manifiesto coincidente. | Verificar [Azure Pipelines](https://github.com/JuanBZ92/TravelCompanion/blob/0573ff74b88407214ebe8f14d67c2f2ccc1e9665/azure-pipelines.yml) en Build, RelationalAndMobile, TerraformValidate y ReleaseCandidate. El push, un estado pendiente sin ejecuciones o una compilación local no acreditan esta condición. Si falta CI, registrar qué falta y continuar la revisión local. |
| REL-04 | Con autorización específica para desplegar en Render, registrar versión previa, respaldo y procedimiento de reversión. Migrar solo la base de beta si corresponde. | Verificar SHA servido, `/health` y `/health/ready` con HTTP 200 y `database=ok` en la segunda respuesta. Probar acceso sintético, lectura y escritura desde el APK fuera de ADB. Ante fallo, detener la distribución y aplicar la reversión autorizada. |

### B04-08 · Validación independiente y decisión

| ID | Flujo y condición de aceptación | Cómo comprobarlo |
|---|---|---|
| FIN-01 | Repetir V7, V14 y V21 desde instalaciones limpias contra el candidato remoto, sin depender del túnel local. | Recoger versión y SHA-256 del APK, SHA de API, entorno, dispositivo, idioma, escala y evidencia por viaje. Repetir MAP-01 para el paquete y firma finales. Revalidar BUS-04 solo si se va a ofrecer Places real. |
| FIN-02 | Una persona ajena al desarrollo completa V7 sin instrucciones de navegación en una sesión supervisada previa a la distribución. Recibe un equipo con el instalador autorizado, su PIN sintético y las metas del viaje. | Observar si instala, explora Free, accede, configura hotel y fechas, agrega una visita, acepta una idea y encuentra su agenda sin red. Anotar ayudas y abandonos por tarea. Si requiere ayuda para completar una tarea, corregir y repetir. Sin probador disponible, queda pendiente. |
| FIN-03 | Cada ID tiene resultado explícito y evidencia de la revisión final. | Comparar todas las filas contra el código de producción, pruebas y capturas. Repetir lo afectado por cambios posteriores. Revisar diff y estado de Git, restaurar ajustes, cerrar servicios temporales y registrar pendientes con responsable o condición de desbloqueo. |

## 3. Reglas de cierre

| Decisión | Condición mínima |
|---|---|
| Pruebas locales de ingeniería | ENT-01 a ENT-03 aprobados. Se puede avanzar con dobles y registrar controles nativos pendientes. |
| Beta interna distribuible con YUKU | B04-01 a B04-08 aprobados para el candidato exacto, incluidos mapa físico, viajes, CI y prueba independiente. Se admite BUS-04 pendiente únicamente si Places está apagado y la búsqueda sin coincidencias ofrece carga manual. Indicar expresamente esa limitación. |
| Beta con búsqueda externa | Todo lo anterior más BUS-04 aprobado en el entorno autorizado y configuración efectiva verificada. |
| Distribución retenida | Cualquier control exigible fallido, pendiente o sin evidencia. Identificar ID, síntoma, pasos, dependencia externa, qué sí puede probarse y acción para desbloquear. Nunca certificar un caso nativo solo con pruebas de lógica. |

**Límites de la ejecución futura.** Usar PIN o contraseña, sin biometría ni TalkBack. Dejar constancia del lector de pantalla sin ejecutar. Conservar configuración del teléfono personal. Preferir escalas e idiomas aplicados solo a la app. Si una combinación requiere modificar el sistema sin autorización, dejar constancia y usar un dispositivo de prueba habilitado. No registrar credenciales ni datos personales. No activar ventas, tráfico facturable, envíos, despliegues o distribución a terceros sin autorización específica para cada acción.

**P2 para otra etapa.** Suscripciones reales y emisión de PIN, renovaciones, avisos reales, iOS, optimización de rutas por proveedor externo y propuestas de más de siete días en una operación. Anotar también las mejoras descubiertas fuera del alcance sin reabrir criterios ya verificados.

## 4. Texto para iniciar el próximo goal

> Implementá los ocho lotes de PLAN_MEJORAS_04.md en el orden y con las dependencias indicadas. Antes de modificar código, registrá todos los IDs en VERIFICACION_04.md. Conservá el acceso Free sin cuenta, los PIN sintéticos, la hora del viaje y la planificación automática solo con YUKU. Validá V7, V14 y V21 con la API local y, cuando esté autorizado, con el candidato HTTPS. Registrá las pruebas, mediciones y decisiones en IMPLEMENTACION_04.md. Corregí las regresiones incluidas y repetí los controles afectados. Si faltan dispositivo, probador, acceso a CI, credenciales o autorización externa, completá lo independiente y documentá los bloqueos concretos. Separá el veredicto local, la beta distribuible y Places real. No avances sobre P2 ni hagas nuevos commits, push, deploy, distribución o consumos reales sin autorización específica para esta ejecución.
