# Implementación 02 de TravelCompanion

**[Última entrega · Integración y pruebas internas](#integracion-02).** Demo Free y viajes con PIN en un entorno local con datos sintéticos. Se aprobaron 1.824 pruebas. Las verificaciones nativas y las restricciones para publicación pública se indican por separado.

## Primera entrega · L-52 a L-61

17 de diciembre de 2026 · [PLAN_MEJORAS_02.md](PLAN_MEJORAS_02.md) · SHA-256 `437396829C73438B1F44C123445035CCC05CBAEC25254337ACFCA3B54AD6FF81`

Alcance autorizado en orden L-52 a L-61. Los otros 40 lotes quedan fuera. Este registro separa implementación, prueba automatizada y observación nativa. No autoriza integrar ni publicar.

Base `main`, HEAD `ae7f96e71d93812bd15879f568bc8aa825e14914`, 1.056 rutas iniciales. Se conservan el trabajo previo, la intención de alta de IMPLEMENTACION.md y las 28 líneas de Figma ya preparadas. Sin commits.

## Resultado y decisión

**10 de 10 lotes LISTO implementados en orden. Verificación parcial.** Hay 55 comprobaciones de código y pruebas superadas y dos comprobaciones nativas pendientes de las 57 registradas. En la copia aislada se aprobaron 1.660 pruebas, con cero fallos y una omisión por falta de una exportación privada. Android y Windows compilaron en Release. iOS y Mac Catalyst quedaron bloqueados durante la restauración local.

**Qué significa mantener bloqueada la integración.** La recomendación es mantener estos cambios fuera de la rama compartida hasta reunir la evidencia de las seis primeras filas del [plan](PLAN_MEJORAS_02.md#L685-L702). No se creó una protección en Git. La implementación puede revisarse y probarse mientras se decide cómo tratar las cuentas Free de clientes anteriores, la prueba de identidad al sustituir el correo y la transferencia de titular. El estado de este registro solo cubre la parte LISTO.

| Área | Qué acredita esta entrega | Qué queda para autorizar la integración |
|---|---|---|
| Cuenta | L-52 conserva la obligación de sustituir la credencial y detiene la compra | L-62 y L-66, clientes anteriores, revocación y recorrido nativo. Una cuenta con credencial temporal conserva la excepción de contraseña actual al cambiarla tras OTP. La sesión capaz de reemplazar el correo merece revisión antes de entregar ese flujo. |
| Administración | L-57 valida PIN en alta y con el mismo titular | L-63 debe definir y comprobar el traspaso entre titulares. |
| Agenda | L-53 a L-55 cubren concurrencia, copias, conflictos, acuses y recuperación | L-79 y recorridos de publicación en UI y dispositivos reales. |
| Sesión | L-56 cubre salida y cambio de cuenta con adaptadores, y 401 en API | L-78 en activación, navegación y sincronización nativas. |
| MAUI y contratos | L-58 cubre ambas superficies desde sus ViewModels. Compilaron dos destinos. | L-80, L-81 y recorridos V-01 a V-06 sobre binarios identificados. Compatibilidad con clientes efectivamente publicados pendiente. |
| Reproducción | Copia aislada, analizadores y regresiones permanentes | El protocolo de limpieza de L-82 y la evidencia faltante de plataforma siguen fuera del alcance. |

Publicar añade L-64 y L-65. Habilitar ventas añade L-72, L-73, L-86 y L-97. Ninguno de estos trabajos se ejecutó. No hace falta terminar todas las optimizaciones para recuperar la recomendación de integrar.

La responsabilidad de implementación y comprobación local en esta ejecución corresponde a Codex. La validación pendiente corresponde a QA móvil. Las casillas marcadas acreditan la comprobación concreta indicada en la bitácora, dentro de los límites de los adaptadores descritos.

## Lista de aceptación previa al primer cambio

TA, TM y TS corresponden a los proyectos de pruebas de API, Mobile y Shared. Los sufijos numéricos desglosan cada criterio del plan. La evidencia de cada bloque se registra en la bitácora.

### L-52 · NUEVO-04

Verificación OTP → cuenta y DTO → nuevo ingreso. TA sesión y TM rutas.

- [x] **L-52.a1** Vínculo individual con credencial temporal.
- [x] **L-52.a2** Cambio de correo verificado conserva obligación y hash.
- [x] **L-52.a3** Recuperación sin sesión coincide con la base y el siguiente login.
- [x] **L-52.a4** Permanente y sin hash mantienen comportamiento.
- [x] **L-52.b1** Las tres entradas OTP respetan ruta y pago detenido.
- [x] **L-52.b2** Reinicio y cancelación mantienen obligación.
- [x] **L-52.b3** Cambio efectivo invalida contraseña temporal.
- [ ] **L-52.b4** Navegación nativa en Release.

### L-53 · NUEVO-02

Bootstrap → memoria y ambas copias. TM almacén real, barrera y persistencia.

- [x] **L-53.a1** Altas secuenciales y solapadas A2+B3.
- [x] **L-53.a2** Orden inverso y discontinuidad.
- [x] **L-53.a3** Edición, borrado y lote sin pérdida.
- [x] **L-53.a4** Sin eventos fuera de ámbito.
- [x] **L-53.b1** Catálogo concurrente y cancelación.
- [x] **L-53.b2** Fallo de segunda copia y reinicio 200/304.
- [x] **L-53.b3** Reparación forzada de copia histórica.
- [x] **L-53.b4** Sin descargas tras converger.

### L-54 · H-02

Asistente → API → PostgreSQL. TA PostgresItineraryIdempotency.

- [x] **L-54.a1** Dos escritores solapados y una revisión esperada.
- [x] **L-54.a2** Sin revisión dos reservas, dos señales y revisión 2.
- [x] **L-54.b1** Repetición tras perder respuesta y sustitución.
- [x] **L-54.b2** Otro viaje avanza y otro escritor no pisa.
- [x] **L-54.b3** Titular ajeno y cambio de viaje rechazados.
- [x] **L-54.b4** Cancelación y compatibilidad sin viaje.

### L-55 · SYN-01 · SYN-01.c

Editor, agenda, asistente, configuración, cola y calendario → acuse. TM almacén y sincronizador, TA relacional.

- [x] **L-55.a1** Resultado falso, error o elemento ausente deja pendiente.
- [x] **L-55.a2** Cambio de viaje impide acusar el nuevo ámbito.
- [x] **L-55.a3** Reinicio y 304 recuperan una vez sin repetir POST.
- [x] **L-55.a4** Free y versión posterior intactos.
- [x] **L-55.b1** Dos clientes y acuse perdido sin duplicación.
- [x] **L-55.b2** Reconciliar contenido y revisión tras cierre parcial.

### L-56 · CTA-03 · CTA-03.c

Salida → sesión → recordatorios y mapa. TM salida y servicios efectivos.

- [x] **L-56.a1** Retener lectura al activar A y doble salida.
- [x] **L-56.a2** Bloqueo inmediato e ingreso B antes de liberar.
- [x] **L-56.a3** Sin alarma o limpieza tardía sobre B.
- [x] **L-56.b1** Token accesible produce una revocación y 401 tras acuse.
- [x] **L-56.b2** Fallo de lectura o red y reinicio local.
- [x] **L-56.b3** Mapa en curso y aislamiento de B.

### L-57 · ADM-01 · ADM-01.b/c

Razor Guardar viaje → credencial del mismo titular. TA POST Admin y acceso.

- [x] **L-57.a1** Seis y espacios exteriores normalizados.
- [x] **L-57.a2** Cuatro, texto, espacios interiores y reservado rechazados sin escritura.
- [x] **L-57.b1** Colisión activa, pendiente y pase.
- [x] **L-57.b2** Rol y antifalsificación.
- [x] **L-57.b3** Edición vacía conserva hash y login histórico de cuatro y seis.

### L-58 · SYN-03 · SYN-03.d

Manifiesto → Hoy y Carpeta. TM preparación y UI Release.

- [x] **L-58.a1** Catálogo fallido o vacío válido.
- [x] **L-58.a2** Nueva versión, cancelación y ciudad.
- [x] **L-58.a3** Reinicio sin red y evento.
- [x] **L-58.b1** Recuperación con fecha y recurso pendiente.
- [x] **L-58.b2** Idioma y aislamiento A/B.
- [ ] **L-58.b3** Visual nativa ES/EN, texto largo y sin duplicados.

### L-59 · EXT-05

Listados → paginación. TA PostgreSQL y recomendaciones.

- [x] **L-59.a1** Tamaños 0, 1, 64, 100, 101.
- [x] **L-59.a2** Orden, caché y permisos normales.
- [x] **L-59.b1** Páginas extremas vacías con total correcto.
- [x] **L-59.b2** Sin repetición ni error SQL.

### L-60 · NUEVO-05

Horario → recomendación. TA apertura y ranking.

- [x] **L-60.a1** Medianoche válida e inválida en ES/EN.
- [x] **L-60.a2** Cierre exacto y desborde.
- [x] **L-60.b1** Varias franjas, huecos, datos desconocidos.
- [x] **L-60.b2** Consumidores y orden diurno preservados.

### L-61 · NUEVO-07

Banco diario → metadatos. TA fuente y ejecución de banco.

- [x] **L-61.a1** Cantidad real en cada escenario.
- [x] **L-61.a2** Fuente variante determina cantidad.
- [x] **L-61.b1** Calentamientos y repeticiones intactos.
- [x] **L-61.b2** Escenarios, contadores y carga preservados.

## Bitácora de ejecución

Los recuentos focalizados corresponden a pasos intermedios. El balance final se toma de las suites ejecutadas sobre las fuentes finales. Las referencias de código usan A para API y M para Mobile bajo `src/TravelCompanion.*`. TA, TM y TS viven en `tests`.

### L-52 · Cambio obligatorio después del OTP

- `A/Services/EmailAccountService.VerifyCodeAsync` conserva la obligación si hay hash y devuelve el mismo estado en el DTO. La cuenta sin credencial conserva el comportamiento anterior. Se mantienen los requisitos de contraseña actual del servidor.
- `LoginViewModel.RecoverWithEmailAsync`, `AccountViewModel.VerifyEmailAsync` y `PaywallViewModel.BuyAsync` redirigen a la ruta de cambio al guardar la sesión. La última detiene el pago. No se modificó la política para sustituir un correo.
- En `CommercePlanningTests` fallaron las tres variantes de credencial temporal antes del ajuste. Dos controles esperaban una clase MVC distinta. Se corrigió el oráculo para verificar el campo de validación y la persistencia del hash original. El pago llegaba a crear una intención. Tras la corrección pasaron 42 casos de API y 43 de móvil en los filtros iniciales. Se ampliaron los tests a los tres ViewModels de producción con Shell y transporte simulados. Las seis combinaciones de entrada y cancelación pasaron en `52routes`. Incluye nueva instancia de sesión y prueba de rechazo de la clave temporal sustituida en API.
- Falta el recorrido nativo en Release. La política histórica de identidad y la prueba para reemplazar un correo se mantienen fuera del alcance.

### L-53 · Escrituras de agenda y catálogo

- `M/Services/MobileBootstrapStore` ordena la lectura, composición y guardado de las dos copias. Se distingue la invalidación de respuestas de red de la vigencia de las operaciones locales en cola. El catálogo conserva la agenda actual. Un salto de versión o repetición dudosa persiste una marca para lectura canónica incluso ante 304. Una copia histórica incompleta con número coincidente se repara al forzar lectura canónica. La versión por sí sola no detecta corrupción previa.
- `tests/TravelCompanion.Mobile.SyncHarness` compila servicios de producción como biblioteca de pruebas .NET 10. TM la referencia con alias para evitar los dobles homónimos de otras pruebas, sin paquetes nuevos. `MobileBootstrapConcurrencyTests` usa barreras en persistencia, JSON en memoria y adaptadores de transporte y despacho de UI.
- Serie inicial de once casos, diez fallos reproducidos y control secuencial correcto. Primer filtro corregido, 18/18 incluyendo la prueba de copias existente. Serie ampliada de 26 casos verde en `52routes` junto con las seis pruebas de OTP. Cubre orden inverso, edición, borrado, lote, catálogo, cancelación, cambio de ámbito, fallo en segunda copia, reinicio, 200 y 304. Sin acceso al almacén de un teléfono.

### L-54 · Serialización por viaje

- `A/Services/ItineraryService.SaveItineraryItemAsync` resuelve el catálogo antes de abrir la transacción, bloquea el viaje con `TripConcurrencyLock` y vuelve a leer los datos vigentes. `AiController` aporta la recarga de la autorización efectiva sin reutilizar el contexto de la petición. Se mantienen los dos alias, la resolución del viaje por sesión, el 400 de conflicto y la repetición por clave anterior a la comparación de revisión.
- `TA/PostgresItineraryIdempotencyTests` usa conexiones propias y una tercera que retiene la fila. Espera a que ambos procesos estén bloqueados con un límite, sin depender de un retraso fijo. En la primera pasada, 2 de 9 fallaron. Con revisión esperada 0 se aceptaban ambas operaciones y sin revisión se obtenía [1, 1]. Tras el cambio, un conflicto completo o revisiones [1, 2] respectivamente. Se comprueban también señal, sustitución, propietario, editor concurrente, otro viaje independiente, cancelación, cambio de permiso y contexto EF con datos previos.
- El filtro inicial ampliado aprobó 207 casos. `54access` aprobó 209 tras incorporar la prueba entre clientes y la revocación durante la espera. PostgreSQL 17 aislado en loopback. La política de concesiones de cuentas mixtas queda intacta.

### L-55 · Acuse y aplicación local

- `MobileBootstrapStore.ApplyConfirmedAsync` reúne la decisión sobre acuse y recuperación para editor, eliminación, configuración, chat, cola y calendario. `MobileSyncStateStore` evita bajar la revisión o acreditar otro contexto. Solo un conjunto de respuestas consecutivas puede avanzar varias revisiones de una vez. `OfflineMutationQueueService` separa el fallo de red del fallo local y retira cada confirmación antes de aplicar la caché, conservando el trabajo todavía sin enviar.
- TM reprodujo cinco fallos iniciales, entre ellos la cancelación tras confirmar, el salto y la aplicación al viaje equivocado. Se detectó también una regresión del total de la cola durante el cambio y se fijó con aserción. El filtro de sincronización, concurrencia y configuración terminó con 57 aprobadas. Incluye Free, interrupción de copia, estado más nuevo, respuesta sin ítem, lote parcial, cierre y recuperación 304.
- `TA/PostgresItineraryIdempotencyTests.Mobile.cs` enlaza la misma biblioteca móvil de pruebas. Dos clientes usan colas y almacenes separados. Se descarta el acuse después de guardar en PostgreSQL, se reintenta con la misma clave y se corta después de guardar el ETag. Ambas copias en cada cliente coinciden en contenido y revisión 2 con el resultado del controlador de agenda y hay dos señales. Una descarga de agenda por cliente, sin más POST tras confirmar. PostgreSQL y servicios reales, adaptadores HTTP y disco sintéticos. Se cubren las claves ya conservadas por la cola, sin implementar la persistencia de intención del editor de L-71.
- Un almacenamiento que tampoco permita guardar el propio acuse sigue limitando la recuperación local. La deduplicación del servidor sigue siendo necesaria. Las pruebas nativas quedan separadas.

- La revisión final reprodujo tres pérdidas de estado por respuestas tardías de sincronización, con HTTP 200 y 304 y con acuse de catálogo. `MobileSyncStateStore.CheckCoreAsync` vuelve a leer dentro de la sección de escritura después de la red. Una versión anterior del mismo viaje conserva la revisión mayor y descarta el ETag que dejó de corresponder. El filtro ampliado pasó 55/55.
- Otra prueba mostró que un acuse tardío en `BuilderTripStore` podía cambiar la revisión 5 por la 3. Ahora valida la sesión y el viaje, ordena las escrituras locales y descarta la agenda incrustada si avanza solo la revisión. El editor y el calendario actualizan ese número después de aplicar el contenido. En Hoy, una configuración anterior ya no rebaja la revisión válida de la agenda. `55setupGreen` aprobó 78/78. Las pruebas ejercitan los servicios y el coordinador. La interacción con las pantallas de importación y edición requiere verificación nativa.

### L-56 · Salida con lecturas pendientes

- `M/Services/ReservationReminderService.RefreshAndCountAsync` reserva el semáforo para actualizar alarmas, lo libera al esperar credenciales, permiso o red y comprueba generación, contexto, cuenta y viaje al retomar. `SessionLogoutService` cancela esperas del mapa antes de limpiar. `FreeMapStore` y `OfflineCacheService` interrumpen la espera sin dejar una segunda escritura de clave en paralelo. `OfflineSyncCoordinator` evita leer la cola cifrada sin sesión o publicar el recuento en otro contexto.
- `TM/SessionLogoutCoordinatorTests` ejecuta los servicios reales enlazados en `tests/TravelCompanion.Mobile.LogoutHarness`, separado de los dobles existentes mediante alias. Se simulan las fronteras de dispositivo, permiso, red y almacenamiento seguro. Límite de cuatro segundos por espera de control. Doble salida, ingreso de B antes de liberar A, revocación única con token, fallo sin acuse, reinicio local, mapa en curso y resultado de permiso tardío. En el primer filtro pasaron 10/11. La invalidación de bootstrap podía cancelar la operación. Se acepta cancelación o resultado nulo y se exige ausencia de archivos de A. Filtro final de esta etapa con 137/137, incluidos 14 casos del coordinador.
- La prueba `TA/FreeBuilderTrialTests.Account.cs` usa la API de pruebas y verifica 204 y luego 401 para A, manteniendo acceso B. La revocación sin acuse remoto queda sin confirmar aunque termine la salida local. Si el primer guardado nativo de la clave se suspende, B puede entrar y la siguiente escritura cifrada espera esa clave. L-78 y la verificación de plataforma continúan pendientes.

### L-57 · PIN en administración

- `A/Pages/Admin/Reservations.cshtml.cs` aplica `NormalizePin` al enlazar antes de la validación del formulario. Se conserva el control de seis dígitos en emisión. Se eliminó el límite HTML que truncaba un PIN pegado con espacios. Una edición vacía del mismo titular conserva el hash.
- `TA/AdminPinEndpointTests` usa el POST Razor con cookie, rol y antifalsificación. Se cubren texto, espacios interiores, cuatro dígitos en emisión, colisiones con viaje, borrador y concesión, y relectura independiente. Se comprueba también la regla de reserva directamente porque la longitud ya rechaza el valor reservado. Corregido un error de tipos en la preparación de datos, `57red2` reprodujo el rechazo de los espacios exteriores. `57green` aprobó 25/25 con administración y acceso histórico de cuatro y seis dígitos. ADM-01 conserva la dependencia L-63 para cambios de titular.

### L-58 · Estado sin conexión en Hoy y Carpeta

- `M/Services/TripPreparationProgress` comparte el estado, la fecha y los recursos pendientes. `ScheduleViewModel.Offline` y `TripPreparationViewModel` leen la caché del ámbito vigente. `SchedulePage.xaml` muestra el texto con el estilo editorial y ajuste de línea en la parte de itinerario. Se actualiza tras un cambio de agenda y al regresar desde otro panel, incluso pasando por Gastos. Solo se muestra un aviso por descarga incompleta. Sin descarga extra para proyectar el estado.
- `TM/TripPreparationViewModelTests` ejecuta el parcial real de Hoy, el ViewModel de Carpeta y el servicio de preparación. Sustituye el resto de la cronología y las fronteras de red y caché. Los dos casos iniciales fallaron antes del cambio. Se reprodujo después un aviso duplicado en Carpeta y se corrigió. El filtro ampliado de preparación, recuperación y Hoy terminó en 96/96.
- Se contrastaron ES/EN, contenido faltante o vacío válido, fecha, título largo, interrupción, ciudad, revisión nueva, reapertura con la misma caché, reconexión y descarte de respuestas de otra cuenta. Se complementa con las pruebas del manifiesto y del evento. Quedan pendientes el ciclo nativo, el resultado visual de la navegación y la lectura del texto en pantalla.

### L-59 · Páginas extremas

- `A/Controllers/Pagination.cs` calcula el desplazamiento en `long` y lo convierte a entero solo si es menor que el total. La extensión de EF para destinos y paquetes y el listado de `RecommendationsController` evitan `Skip` fuera de rango. Places mantiene su regla.
- `TA/PostgresPaginationTests` usa PostgreSQL y el controlador real con catálogo sintético para recomendaciones. Una vez registrada la fábrica de errores de MVC, `59red2` devolvía la primera fila cuando debía devolver vacío. `59green` aprobó 2/2 incluyendo la exclusión de contenido de pago. Tamaños 0, 1, 64, 100 y 101, límites 67.108.865 × 64, páginas 21.474.837 y 21.474.838 de tamaño 100 e `int.MaxValue`. Se verifican el total, las banderas, el orden, la autorización, el paquete bloqueado y 304 donde ya existía ETag. Sin excepción SQL. La prueba llama a las acciones directamente.

### L-60 · Ventanas de apertura

- `A/Services/RecommendationOpeningHours.IsOpenDuring` suma el tiempo desde la última apertura y la duración completa de la visita, usando la resta circular de `TimeOnly`. Una única franja debe contener la visita. No se combinan franjas separadas. Se conserva el tratamiento de extremos iguales, datos ausentes e inválidos y etiquetas de comida.
- `TA/PlanningOpeningHoursTests` reprodujo en ES y EN que una visita de 23:30 a 00:30 clasificaba primero la opción diurna. Dos fallos y dos controles correctos antes. `60green` aprobó 12/12 con límites exactos, continuación del día previo, huecos, varias franjas y orden diurno. Los datos son sintéticos.

### L-61 · Cardinalidad del banco

- `tools/DayPlanPerformance/Program.cs` obtiene `recommendations` desde `DayPlanTestWorld.Source` antes del cronómetro. Se retiró el parámetro de 500 por ciudad que no intervenía en el sembrado relacional. El campo describe todas las entradas ofrecidas por la fuente, antes de filtrar candidatos o formar paradas.
- La comprobación de `61red.json` detectó 1.000 en las tres filas. `TA/DayPlanServiceTests` contrasta las 120 entradas originales y un subconjunto de siete. `61green` pasó 62/62. El banco corregido devolvió 120 para 1, 3 y 7 días, con 100 planes existentes, primera llamada, cinco calentamientos y treinta muestras por escenario. Se mantuvieron los contadores de comandos, memoria, ideas y consultas de catálogo. No se infiere una mejora de velocidad de este cambio.

## Verificación conjunta

### Candidato reproducido

La raíz de entrada tenía 65 modificaciones sin preparar, una alta con cambios en Figma, una intención de alta de `IMPLEMENTACION.md` y 28 rutas sin seguimiento. La estadística inicial de cambios sin preparar fue de 67 archivos, 2.351 líneas agregadas y 519 eliminadas. El estado final conserva HEAD, las 28 líneas de diseño ya preparadas y la intención anterior. Solo se agregó al índice la intención de alta de este registro, sin contenido preparado para commit. No se prepararon cambios de código.

Comparando SHA-256 por ruta al inicio y al cierre, cambiaron **60 rutas propias**. Son 9 en API, 23 en Mobile, 9 en TA, 13 en TM, 4 en bibliotecas auxiliares de prueba, una en el banco y este registro. De esas 60, 12 son altas. No se eliminó ninguna ruta inicial. `git status --porcelain=v1 -uall` al cierre muestra 94 modificaciones sin preparar, 2 intenciones, una alta con cambios y 40 rutas sin seguimiento. El diff de Git incluye trabajo previo y excluye las altas sin seguimiento. No representa por sí solo esta entrega.

| Conjunto | Rutas | SHA-256 |
|---|---:|---|
| Árbol inicial sin los cinco informes existentes | 1.051 | `2B80E40247C31C0BDA0392CEED7012D903462E3650A9691246D739EB952F0362` |
| Árbol final sin los seis informes | 1.062 | `91D159E6472C6EC2FB4925B5545F3CDB839317EC63ACC062E89916248CEA0BD4` |
| Candidato, verificado en origen y copia antes y después de las suites | 1.051 | `31CE5597B1AE98A52A6FAB7A06A597A487A6847DA57CAE85D6780F861DD4320C` |

Se enumeraron las rutas con `git -c core.quotepath=false ls-files --cached --others --exclude-standard` y `Sort-Object -Unique` en PowerShell. En las dos primeras filas se unieron los hashes hexadecimales en mayúsculas con LF sin salto final, en UTF-8. Se omitieron `AUDITORIA.md`, `VERIFICACION.md`, ambas versiones de PLAN_MEJORAS e IMPLEMENTACION. En el candidato se excluyeron además `outputs/`, `artifacts.zip`, el libro de la raíz y los documentos `docs/plans/figma-premium-pilot.md` y `docs/plans/free-map-pins.md`. Su huella incluye las rutas en cada línea, con formato `SHA256  ruta/relativa`, dos espacios y el mismo separador LF.

Se usó una copia de archivos sin `.git`, salidas ni cachés de compilación anteriores bajo `%TEMP%/tc02-2e40dc9c`. Las 16 fuentes y pruebas previas marcadas en [VERIFICACION.md](VERIFICACION.md#L353-L370) estaban presentes y entraron en la copia. Deben acompañar a la base que se revise.

- `src/TravelCompanion.Api` incluye `Services/RecommendationOpeningHours.cs`.
- `src/TravelCompanion.Mobile` incluye `Services/MobileBootstrapCopies.cs`, `ViewModels/TravelChatViewModel.CardLocalization.cs`.
- `tests/TravelCompanion.Api.Tests` incluye `AdminPageFactory.cs`, `AdminPinEndpointTests.cs`, `CapturedLog.cs`, `FreeBuilderTrialTests.Account.cs`, `LogPrivacyTests.cs`, `MobileSyncETagTests.cs`, `NotificationWorkerTests.cs`, `PlanningOpeningHoursTests.cs`, `PostgresPinGenerationTests.cs`, `PostgresPlacesDestinationTests.cs`, `PostgresReminderTitleTests.cs`.
- `tests/TravelCompanion.Mobile.Tests` incluye `MobileItinerarySyncTests.cs`, `TravelChatCardLocalizationTests.cs`.

Además, la base local ya usa `FreeMapPinStyle.cs`, los dos `FreeMapPinIcons.cs` de Android y Apple y los cuatro SVG `pin_free` y `pin_pass` con sus variantes seleccionadas. La copia los incluyó como dependencias existentes de FreeMap. No se editaron esos siete archivos ni se validó el diseño. Los cambios de sesión en `FreeMapStore.cs` se limitan a L-56. Se preservó `Directory.Build.props`. El uso de alias y enlaces de prueba permite compilar los servicios de producción sin referencias de la app a TA o TM. No se agregaron paquetes externos.

Las 11 altas de código de esta ejecución que Git todavía muestra sin seguimiento son las siguientes.

- `src/TravelCompanion.Mobile` incluye `ViewModels/ScheduleViewModel.Offline.cs`.
- `tests/TravelCompanion.Api.Tests` incluye `PostgresItineraryIdempotencyTests.Mobile.cs`, `PostgresPaginationTests.cs`.
- `tests/TravelCompanion.Mobile.LogoutHarness` incluye `LogoutDependencies.cs`, `TravelCompanion.Mobile.LogoutHarness.csproj`.
- `tests/TravelCompanion.Mobile.SyncHarness` incluye `SyncDependencies.cs`, `TravelCompanion.Mobile.SyncHarness.csproj`.
- `tests/TravelCompanion.Mobile.Tests` incluye `MobileBootstrapConcurrencyTests.cs`, `MobileSyncFixture.cs`, `ScheduleOfflineTestDependencies.cs`, `SessionLogoutCoordinatorTests.cs`.

### Resultados sobre la misma copia

| Paso | Resultado | Evidencia |
|---|---|---|
| Shared, API, worker y banco | Release con analizadores, cero errores y cero avisos | Cuatro logs de compilación |
| TA, PostgreSQL local habilitado | 705 aprobadas, 0 fallidas, 1 omitida | `apiFinal.trx` |
| TM | 846 aprobadas, 0 fallidas, 0 omitidas | `mobileFinal.trx` |
| TS | 109 aprobadas, 0 fallidas, 0 omitidas | `sharedFinal.trx` |
| Filtro PostgreSQL | 54 enumeradas, 54/54 con pooling y 54/54 sin pooling. Las mismas 54 ya están en TA. | `pgList.log`, `pgFinal.trx` y `pgNoPool.trx` |
| Android Release | 0 errores y 206 avisos XC0025. Optimización de ensamblados y AOT de Mobile para ARM64 y x64 observados. | APK, AAB, DLL y log por plataforma |
| Windows Release | 0 errores y 244 avisos, 206 XC0025, 36 MVVMTK0045 y 2 CS0169 | EXE, DLL y log por plataforma |
| iOS y Mac Catalyst | Restauración local fallida, NU1101. Faltan referencias 26.0 y runtimes de iOS, incluido el simulador x64, y la referencia 26.0 de Mac Catalyst. Sin Xcode. | Logs por plataforma |
| Banco PostgreSQL | Salida validada, 120 entradas en cada escenario, 30 muestras por escenario. Mediana de 28 comandos en los tres. | `bankFinal.json` |

Se compararon nombres base y multiplicidades en los TRX frente a `artifacts/g4-64bcab/repeat*.trx` y `%TEMP%/tcv4-64bcab/TravelCompanion.*.Tests.trx`. Ningún nombre perdió casos. TA suma 17 y TM suma 80. Las dos ejecuciones filtradas coinciden entre sí y con el subconjunto de TA, incluidas la prueba de dos dispositivos simulados y la de paginación. La única omisión es `YukuTripEndpointTests.Local_November_export_preserves_all_visits_and_updates_one_dinner_in_memory`. No se suministró la exportación privada. Las advertencias de MAUI coinciden por categoría y cantidad con la referencia. Se conservó la configuración de los enlaces de localización. El análisis local de paquetes no incluyó una consulta de vulnerabilidades en línea.

Las ejecuciones de TA y ambos filtros se sucedieron en serie, con la concurrencia normal de xUnit. La compilación MAUI usó salidas separadas y se solapó con parte de las pruebas. No se reprodujo deliberadamente la contención del lote L-82. Las marcas de tiempo del banco no se usan para comparar velocidad.

### Comandos y aislamiento

Windows, PowerShell, SDK .NET 10.0.401 y PostgreSQL 17.10. Comprobaciones iniciales con `rtk git status --short`, `rtk git diff --stat`, Git sin comprimir para revisar los cambios, `dotnet --version`, `dotnet workload list`, `adb devices` y `emulator -list-avds`. Serena no estaba disponible. Se usaron búsquedas y lecturas locales. Sin instalaciones ni cambios en la configuración del repositorio.

Los logs intermedios se encuentran en `artifacts/impl02` y los finales bajo `artifacts/impl02` en la copia temporal. Los comandos siguientes resumen la ejecución final desde la raíz de la copia. Se capturó cada salida y su código, con restauración desde la caché local, variables de proceso de pruebas, telemetría desactivada, sin aceptar snapshots, proxy de pruebas en loopback y excepción para localhost. Se usaron sustitutos de proveedores, datos sintéticos y una URL móvil de revisión. No se accedió a producción ni se enviaron datos a servicios externos.

~~~powershell
$out = Join-Path $PWD 'artifacts/impl02'
$A = 'tests/TravelCompanion.Api.Tests/TravelCompanion.Api.Tests.csproj'
$M = 'tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj'
$S = 'tests/TravelCompanion.Shared.Tests/TravelCompanion.Shared.Tests.csproj'
$T = 'tools/DayPlanPerformance/DayPlanPerformance.csproj'
$mobile = 'src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj'
$shared = 'src/TravelCompanion.Shared/TravelCompanion.Shared.csproj'
$local = @("-p:RestoreSources=$HOME/.nuget/packages", "-p:NuGetAudit=false")
$release = @('--verbosity','minimal','-c','Release','-p:RunAnalyzers=true','-p:EnableNETAnalyzers=true')
$flags = @('--artifacts-path',"$out/cpu") + $release + $local
foreach ($p in 'TravelCompanion.Shared','TravelCompanion.Api','TravelCompanion.Notifications.Worker') {
    dotnet build "src/$p/$p.csproj" @flags
}
# TRAVELCOMPANION_TEST_POSTGRES apunta exclusivamente a la instancia efímera local.
foreach ($suite in @(@($M,'mobileFinal'),@($S,'sharedFinal'),@($A,'apiFinal'))) {
    dotnet test $suite[0] @flags --logger "trx;LogFileName=$($suite[1]).trx" --results-directory $out
}
$filter = 'FullyQualifiedName~Postgres'
dotnet test $A @flags --no-build --no-restore --list-tests --filter $filter
dotnet test $A @flags --filter $filter --logger 'trx;LogFileName=pgFinal.trx' --results-directory $out
$original = $env:TRAVELCOMPANION_TEST_POSTGRES
$env:TRAVELCOMPANION_TEST_POSTGRES += ';Pooling=false'
dotnet test $A @flags --filter $filter --logger 'trx;LogFileName=pgNoPool.trx' --results-directory $out
$env:TRAVELCOMPANION_TEST_POSTGRES = $original
dotnet build $T @flags
dotnet "$out/cpu/bin/DayPlanPerformance/release/DayPlanPerformance.dll" "$out/bankFinal.json"
foreach ($tfm in 'net10.0-android','net10.0-windows10.0.19041.0','net10.0-ios','net10.0-maccatalyst') {
    $platform = @('--artifacts-path',"$out/$tfm",'-p:TravelCompanionApiBaseUrl=https://127.0.0.1:1') + $local
    $extra = @()
    if ($tfm -eq 'net10.0-ios') { $extra = @('-p:RuntimeIdentifier=iossimulator-x64','-p:PlatformTarget=x64') }
    dotnet restore $mobile --verbosity minimal "-p:TargetFramework=$tfm" @extra @platform
    if ($LASTEXITCODE) { continue }
    dotnet restore $shared --verbosity minimal @platform
    if ($LASTEXITCODE) { continue }
    dotnet build $mobile -f $tfm --no-restore @release @extra @platform
}
~~~

PostgreSQL se inicializó con `initdb` en un directorio nuevo, autenticación SCRAM y clave efímera por canal restringido al usuario. `pg_ctl` escuchó solo en 127.0.0.1 con un puerto temporal y se detuvo desde `finally`. El control posterior no encontró `postmaster.pid` en ninguno de los 16 directorios de ejecución o intento, incluida la copia final. La política del entorno rechazó la eliminación recursiva de cinco directorios `artifacts/impl02/backend/pg54-*`. Quedaron fuera de Git junto con otros artefactos temporales y registros locales de pruebas. No se eliminó trabajo previo.

### Qué falta comprobar en dispositivos

`adb devices` y `emulator -list-avds` no mostraron dispositivos ni emuladores disponibles. Compilar no acredita la ejecución del APK ni de la aplicación Windows. No se realizaron recorridos nativos, activación de TalkBack, biometría ni cambios de ajustes. La cobertura de lector de pantalla queda sin ejecutar. Los binarios de revisión apuntan a loopback sin servicio. Para pruebas de dispositivo hace falta una API local de revisión alcanzable y registrar la huella de cada binario que se pruebe.

- **L-52.b4.** Ingreso, Cuenta y compra tras OTP, cancelación, atrás, suspensión, arranque en frío y sustitución con PIN o contraseña. Comprobar que la compra no continúa mientras siga pendiente el cambio.
- **L-58.b3.** Hoy → Carpeta → Gastos → Hoy y reanudación. Validar estado único tras fallo, vacío, reintento sin red, regreso de conexión y cambio de viaje. Revisar ES/EN, fecha, título largo, teclado, texto ampliado dentro de la app, contraste y controles de 48 dp.
- El servidor probado es el árbol actual. Se cubrieron campos omitidos, control de sesión, accesos históricos y dobles móviles. No se certifica una combinación con clientes publicados o servidores anteriores. Tampoco se validaron el puente Apple, las alarmas nativas ni la interacción de los dos clientes en hardware.

### Huellas de ejecución

Huellas SHA-256 calculadas sobre los archivos de la copia final. Los nombres de plataforma identifican el directorio de salida, independiente del de CPU.

| Evidencia | SHA-256 |
|---|---|
| `apiFinal.trx` | `CC70C2404ACA6F052803BA6A374F92091CB68329E4196DAAA9B0007188496CBA` |
| `bankFinal.json` | `EE9D753D007086D058BA94E5AB0161DF1F64C12DC840FE50259D6C974C8AB918` |
| `DayPlanPerformance.dll` | `D856D29119A6CA77370C2E255AB9EDAAEE3886D7B73E6155FCBF4B273496B2BF` |
| `TravelCompanion.Api.Tests.dll` | `0F167421EFC1080C5BB421555D79FCF72C7404091D04F8E51331CEA599614811` |
| `TravelCompanion.Api.dll` | `1E71426D32FB3E053965415416CAF117C4B86D21BBDB95BC4780E91D15C4EF10` |
| `TravelCompanion.Mobile.LogoutHarness.dll` | `9C77A15D58D03DF947CC11211AF21A0CC91EA0C03519280C6515925200B1D33E` |
| `TravelCompanion.Mobile.SyncHarness.dll` | `A2EE33220B0C66D645C3BC85E5654EE84D2EB532343D2A4170A8F6209318258C` |
| `TravelCompanion.Mobile.Tests.dll` | `59D8204261C55554700C2891ABC7F9D5F6939752ECFE71F8BE17FCF966690FD0` |
| `TravelCompanion.Notifications.Worker.dll` | `DBACB482899336F04D067CCECB7FCE96CEB5FAC945EE26A82083B8DAA7B4F8C3` |
| `TravelCompanion.Shared.Tests.dll` | `014B9F4A410ED1831C19A83200583CC2CB205C6EB95D92CD883D86BF6BB14CE4` |
| `TravelCompanion.Shared.dll` | `6F56A313088D3C3A36E8FE63579B55EA77CB41075D13C199BAF62C9027F52CBE` |
| `mobileFinal.trx` | `250F4C8588C2C9919C6FF5A93D1D3D9F6564C0D6A6071503B4B1455C6E26635C` |
| `android/com.yuku.travelcompanion.app-Signed.aab` | `81067027587B764136DD41122A56B23F22E4CFDBE8825045D9A318488E183E48` |
| `android/com.yuku.travelcompanion.app-Signed.apk` | `C3D3054B42CECF5DADAFAEE09043AF1CAE9C78D69A284CE08B0389CEC4A09B4F` |
| `android/TravelCompanion.Mobile.dll` | `617209F8DB122AF4C48F91A038FA1970473940A630786DC48A92B2B99D530D05` |
| `windows/TravelCompanion.Mobile.dll` | `F9201D173640F366B7F72CF247CB46939584B4EE2FAB7C80A9988AA3566F8101` |
| `windows/TravelCompanion.Mobile.exe` | `6553C3AA1F82E55BCC5BA057C8A49EA5AACE4248EA355DEB8BA5CAFFD3163DF8` |
| `pgFinal.trx` | `7A6526CFC1E9E1F62D62F9B52352386452ACA5E1C1645ABC5A9AEF58216E2CD0` |
| `pgNoPool.trx` | `773BDD185FC6E9D852AB2DA5EB75255570AD48CBD5C2ACDCBFB32710F7147FC0` |
| `sharedFinal.trx` | `60D40AE518C9D4D006810E1E0648EE13757286E94D1336CD2B62221C508C88B4` |

El control de cierre incluyó `git diff --check` y `git diff --cached --check`, ambos con código 0, además de una comprobación de espacios y conflictos sobre las 60 rutas, incluidas las altas. Se volvió a comparar el contenido del candidato con la raíz. Sin commits, fusiones, publicación ni ejecución de otros lotes.

<a id="segunda-entrega"></a>

## Segunda entrega · L-63, L-64, L-66 y L-78

17 de diciembre de 2026 · [Plan revisado](PLAN_MEJORAS_02.md) · SHA-256 `27FCCBAC2DDA5AFBD09451B56823CC2B77A11BFCD7F4318B9C66783563471073`. Esta sección amplía el registro anterior y conserva su evidencia histórica. Base `main` en `ae7f96e71d93812bd15879f568bc8aa825e14914` con trabajo local previo. Sin versiones publicadas ni usuarios reales.

| Lote | Trabajo solicitado | Resultado y alcance |
|---|---|---|
| L-63 · NUEVO-03 | Implementar | Titular inmutable en edición. Pruebas HTTP de administración, publicación y acceso superadas. |
| L-66 · CTA-01 | Implementar | Sustitución deshabilitada. Primer vínculo y recuperación disponibles. Transacción y cortes verificados en PostgreSQL. Falta prueba nativa de la pantalla. |
| L-64 · SEC-01 | Revisar | Revisión local hecha. Siguen cuatro planes en Git. Infraestructura debe resolver el riesgo antes de distribuir el repositorio o desplegar con esas credenciales. |
| L-78 · H-01 | Validar | **Falla reproducible.** No integrar el cambio de sesión en Cuenta hasta aislar los efectos tardíos. Sin corrección en esta entrega. |

La ausencia de usuarios reales elimina la necesidad de migrar cuentas anteriores. La entrada gratuita es el mapa y la demostración sin registro. Una instalación puede tener una sesión técnica. Eso no implica que la persona haya creado una cuenta. Los casos con dos titulares y viajes son sintéticos.

### Lista de aceptación de la segunda entrega

Registrada antes de modificar fuentes. Codex implementa L-63 y L-66, revisa L-64 y valida L-78. El responsable autorizado de infraestructura conserva las decisiones operativas. Las marcas corresponden al alcance concreto de cada prueba.

- [x] **L-63.a1** Administración → POST con rol y antifalsificación. Rechazar A → B con PIN vacío, vigente, pendiente y distinto.
- [x] **L-63.a2** Releer titular, PIN, borrador y concesiones. Publicar y verificar por API que el acceso sigue en A.
- [x] **L-63.b1** Rechazo o fallo intermedio sin escrituras parciales. Control sin rol ni antifalsificación.
- [x] **L-63.b2** Edición en blanco del mismo titular conserva el hash. Alta, relectura y login con los controles de L-57.
- [x] **L-64.a1** Inventario local de artefactos, historial y límites de exposición, con responsable y tratamiento propuesto, sin revelar valores.
- [ ] **L-64.a2** Determinación de vigencia o invalidación acreditada por infraestructura.
- [x] **L-64.b1** Contrastar reglas de exclusión y presencia de planes y estados en un clon local controlado.
- [ ] **L-64.b2** Ausencia de planes y estados versionados y decisión sobre copias e historial.
- [x] **L-66.a1** Cuenta → API. Permitir primer vínculo y recuperación. Impedir reemplazar un correo verificado, incluido el caso de código ya emitido. Rechazar correo reservado.
- [x] **L-66.a2** Dos titulares con y sin viaje, cuenta temporal, correo nuevo y existente. Sesión del titular verificado sin mezcla de viajes ni cambios de contraseña.
- [x] **L-66.a3** Rechazar código vencido y consumido. Doble envío concurrente con un solo éxito.
- [x] **L-66.b1** PostgreSQL. Cortar antes de confirmar y comprobar reversión de la verificación y de la revocación.
- [x] **L-66.b2** Eliminar la ventana entre confirmación y revocación. Probar corte antes de emitir la sesión, pérdida de respuesta y recuperación con código nuevo.
- [x] **L-66.b3** Conservar L-52 y CTA-01.c–e. Verificar PUT, GET, ingesta, retirada y rechazo sin sesión.
- [x] **L-78.a1** Validación de Cuenta. Retener por separado GET, selección, archivado y verificación antes de su primer efecto local.
- [x] **L-78.a2** Retener entre transferencias, completar salida y reentrada con otro titular o con otro viaje del mismo titular.
- [ ] **L-78.b1** Comprobar que la respuesta tardía no modifica la sesión, vista, navegación, datos transferidos, limpieza ni consentimiento de B.
- [x] **L-78.b2** Ejecutar los controles positivos y comprobar por separado el alcance del ensayo nativo.

### L-63 · Edición de viajes

En `A/Pages/Admin/Reservations.cshtml:35-48` se elige titular en el alta. Al editar se muestra el titular de la base. El campo oculto sirve para el formulario y no autoriza el cambio. `Reservations.cshtml.cs:89-175,915-928` compara el titular en el servidor antes del guardado, descarta el formulario manipulado completo y reconstruye los campos desde la base. `TripForm.ApplyTo` ya no asigna titular. Se conserva la rotación normal del PIN para el mismo titular. No se agregó una operación de transferencia.

El POST real también reveló que campos obligatorios del alta impedían guardar o publicar un borrador válido. `A/Pages/Admin/Trips.cshtml.cs:34` delimita el enlace de `CreateInput` al formulario de creación. El alta sigue validándose. Este ajuste permite probar la publicación exigida por L-63.a2.

- Antes, `63redpublish` reprodujo el bloqueo de publicación. `63red3` registró cinco fallos entre las cuatro variantes de reasignación y el selector editable.
- Después, `TA/AdminPinEndpointTests.cs:28-274,317-388` prueba cookie Admin, antifalsificación, alta, cambio prohibido con PIN vacío, vigente, pendiente y distinto, rechazo sin rol y conservación al editar en blanco. La reasignación devuelve la página con error de validación (HTTP 200). Al releer se conservan titular, concesión, revisión, borrador y hashes. Tras publicar, el PIN pendiente de A funciona, el previo devuelve 401 y la sesión ya abierta de A lee la revisión correcta.
- `FailTripSave` interrumpe una edición válida antes de persistir. Las peticiones pasan por `WebApplicationFactory` y EF InMemory. Esa prueba comprueba el rechazo y la ausencia de cambios persistidos en ese punto. No certifica recuperación de una caída física de PostgreSQL. El rechazo de transferencia ocurre antes de escribir.

### L-66 · Vínculo, recuperación y sesiones

| Entrada | Regla y verificación |
|---|---|
| Cuenta o compra sin correo verificado | Se conserva el primer vínculo. El prefijo de visitante en un correo externo por sí solo no permite transferir borradores. El recorrido de una sesión técnica de visitante hacia una cuenta existente sigue comprobando la propiedad de los viajes. |
| Cuenta con correo verificado | Cuenta oculta el botón y la indicación de edición. El comando tampoco abre el diálogo. API rechaza con 400 solicitar o aplicar un código para otro correo, exista o no, incluso si el código se había emitido antes. Se permite acreditar la misma dirección. Cambiarla sigue deshabilitado hasta definir una prueba del titular original. |
| Recuperación | Desde «Recuperar con email» en Inicio se envían ambas peticiones sin token. Una petición que presenta una sesión inválida no se convierte en recuperación. Con un código vigente, un token vencido o revocado produce 401 y el código queda sin consumir. Se indica volver a ingresar en ES y EN, sin reintento anónimo, navegación automática ni compra. |
| Confirmación o pérdida de respuesta | Código, vínculo, revocación y emisión quedan en la misma transacción serializable de PostgreSQL. El código usado no se puede reproducir. Si la respuesta se pierde, se solicita otro desde Inicio y se obtiene una sesión nueva de la misma cuenta. La contraseña temporal todavía obliga al cambio. |

**Puntos modificados.** `A/Services/EmailAccountService.cs:23-40,84-125,182-212,326-348,448-455` relee la sesión dentro de cada intento, descarta la caché HTTP previa y comprueba el origen antes de enviar o consumir. Se excluyen como destinos los dominios internos `travelcompanion.system`, `travelcompanion.local` y `travelcompanion.invalid`. El commit sigue a la emisión de la sesión. La analítica queda fuera. `M/Pages/AccountPage.xaml:47-56`, `M/ViewModels/AccountViewModel.cs:20-30,155-172` y `M/Localization/AppResources{.es,}.resx:186` distinguen verificación inicial de correo verificado. `M/Services/TravelCompanionApiClient.cs:133-155` distingue el 401 del error de código en ambas llamadas. Se reutiliza `SetupSessionExpired`. Inicio y compra conservan sus rutas.

**Pruebas reproducidas con datos sintéticos.**

- Antes de la corrección, `66redA` dio dos fallos y seis controles correctos. La API admitía el pedido de sustitución y el primer vínculo quedaba persistido aunque se cancelara la revocación. En móvil `66mobileRed` abrió el diálogo para un correo verificado. La prueba HTTP del cliente en `httpRed2` reprodujo cuatro respuestas 401 tratadas como error genérico.
- `TA/FreeBuilderTrialTests.Account.cs:45-222` usa HTTP y PostgreSQL. Dos instalaciones distintas inician sesión. A no puede usar el código pendiente de B. B sí puede consumirlo y ambas identidades quedan separadas. También se cubren la respuesta perdida, lectura tras revocación, PUT y GET de consentimiento, ingesta con aceptación, retirada y rechazo sin sesión.
- `TA/CommercePlanningTests.cs:23-89,415-578,628-735` cubre los dos titulares con y sin viaje de destino, la primera asociación, recuperación independiente, clave temporal o permanente y el siguiente login. Incluye correo reservado con código preparado, vencimiento, sesión revocada y cambio de estado después de la lectura inicial. `TA/PostgresItineraryIdempotencyTests.cs:19-81` exige que solo una de dos verificaciones simultáneas tenga éxito. La otra debe rechazar el código. Un error de base ya no cuenta como rechazo correcto.
- `TA/PostgresAccountVerificationTests.cs:12-128` inyecta cancelación en cuatro puntos y relee en otro contexto. Antes de revocar, antes de emitir y justo antes del commit se conservan el correo original, dos sesiones activas y el código sin usar. Después del commit se observa el vínculo, el código consumido y una sola sesión activa. Se prueba el rechazo del token previo y del código repetido, luego la recuperación con otro código. Se eliminó el intervalo entre confirmar y revocar.
- `TM/PaywallViewModelContextTests.cs:14-121` comprueba que no se ofrece sustituir un correo verificado, que el primer vínculo sigue disponible, que una sesión vencida interrumpe Cuenta y compra y que la contraseña temporal impide continuar. La prueba HTTP aislada del cliente real usa respuestas 401 y 400 simuladas, ambas operaciones y dos idiomas. Tras completar las referencias locales del ensayo, `httpGreen` pasó 4/4.

### L-64 · Revisión local de exposición

**Abierto.** Responsable de la decisión y de la evidencia de cierre, la persona autorizada de infraestructura y seguridad. La revisión se limitó a metadatos de Git, nombres, tamaños y reglas de exclusión. No se extrajeron valores, no se ejecutó Terraform y no se consultaron proveedores ni remotos.

- El historial local completo de las referencias disponibles registra una incorporación en `d5507e6`. En `infra/terraform/` siguen `tfplan-travelcompanion-sub` (15 532 bytes), `-continue` (19 477), `-f1` (25 229) y `-free` (25 534), con el mismo prefijo. Los mismos objetos figuran en dos referencias locales de seguimiento remoto. Esto acredita presencia en Git. La distribución efectiva, el acceso público, el contenido sensible y la vigencia de credenciales quedan sin determinar.
- Se usaron `git ls-files`, `git log --all`, `git cat-file -s`, `git ls-tree` y `git check-ignore --no-index`. En un clon local de HEAD (`git clone --shared --no-checkout --no-tags --single-branch` y `git read-tree HEAD` en el clon) solo se restauraron los dos archivos de exclusión. Resultado del índice del clon, cuatro planes y cero archivos de estado o variables reales con las extensiones comprobadas. Ningún plan se extrajo al directorio de trabajo del clon. Los dos estados locales del árbol original están ignorados.
- En HEAD la regla literal `tfplan` deja pasar los cuatro nombres y otro con sufijo de prueba. El cambio local previo `tfplan*` los cubre para altas futuras, pero el índice conserva los cuatro. Ambos árboles ignoran `*.tfplan` en el ejemplo probado, `terraform.tfstate`, su copia `.backup` y `terraform.tfvars`. Los ejemplos `dev.tfvars` y `dev.tfvars.json` quedan fuera de esas exclusiones.
- **Para cerrar** limitar la distribución y documentar quién tuvo acceso a los artefactos, comprobar si contienen credenciales aplicables y acreditar su invalidación o justificar su descarte. Retirar los planes del índice con autorización. Definir qué hacer con historia, copias y clones. Verificar de nuevo el índice y las exclusiones en un clon limpio. No se cambió el índice del proyecto, el historial, los archivos de infraestructura ni las credenciales.

### L-78 · Validación de respuestas demoradas en Cuenta

**Resultado negativo, reproducido tres veces.** En cada ejecución se alcanzaron y liberaron las 24 barreras. Los ocho controles con la sesión original pasaron. Fallaron los 16 ensayos con salida y nueva entrada. Cada fila incluye una entrada con titular distinto y otra con el mismo titular y distinto viaje. Las tres ejecuciones dieron las mismas 48 líneas normalizadas de traza por pasada.

| Respuesta de A retenida | Casos tardíos por pasada | Efecto tras la nueva entrada |
|---|---:|---|
| GET de Cuenta | 2 | Conserva la sesión nueva, cambia el consentimiento local y actualiza la vista anterior. Sin prueba de un PUT al servidor. |
| Seleccionar viaje | 2 | Restaura la sesión seleccionada por A, limpia pendientes, cambia pestañas y navega. |
| Archivar viaje actual | 2 | Restaura a A sin viaje activo, limpia pendientes y documentos y recarga el perfil. |
| Archivar otro viaje | 2 | Preserva la sesión nueva. Lanza una lectura con la credencial anterior y deja un error en la vista antigua. |
| Verificar correo propio o vincular con otro titular | 4 | Al liberar antes del primer efecto local, ejecuta llamadas de transferencia, limpia contenido y reemplaza la sesión. |
| Vínculo detenido después de Diario o después de Gastos | 4 | Continúa desde la transferencia pendiente, limpia el contexto nuevo y guarda el resultado antiguo. |

En total, **12 de los 16** reemplazan la sesión. En las tres variantes de vínculo con reentrada del mismo titular en otro viaje también se pierde su vista previa del planificador. Diario y Gastos conservan los datos comprobados del contexto nuevo. La posibilidad de recrear en el servidor cada reentrada sintética tras fusionar titulares queda sin probar.

El ensayo ejecuta `M/ViewModels/AccountViewModel.cs:51-69,116-186`, salida y persistencia de sesión, consentimiento, caché y almacenes reales. Se simulan API, Shell, notificaciones, preferencias y almacenamiento seguro. La salida completa comprueba revocación solicitada y sesión local vacía antes de entrar de nuevo. Se comprueba que `SaveIfCurrentAsync` con versión antigua sí rechaza la escritura. El flujo de Cuenta usa guardados sin ese control y no vuelve a validar el contexto antes de todos los efectos. `M/Services/DayPlannerStore.cs:64-73` descarta la vista previa por usuario en el caso observado.

El criterio estricto incluye actividad de la vista anterior. Los dos archivados de un viaje no activo se distinguen de los 14 casos con efecto sobre la nueva sesión o su consentimiento. **Bloquea la integración de este flujo de Cuenta.** Para levantarlo, revalidar usuario, viaje y versión antes de cada efecto y entre transferencias, condicionar el guardado y repetir la matriz. Aquí solo se validó. No se modificó la lógica de L-78 ni se ejecutaron otros lotes.

[Traza local](artifacts/impl03/validation78/evidence/primary.out) · [Matriz de prueba](artifacts/impl03/validation78/tests/Probe/AccountInterleavings.cs). Son artefactos locales ignorados y no viajan con un clon. Se contrastaron 79 huellas de las fuentes enlazadas y las cuatro del ensayo. Cero diferencias. La adaptación del cliente HTTP de L-66 se prueba aparte porque este ensayo simula la red.

### Pruebas y compilaciones de la segunda entrega

Las rutas abreviadas `A` y `M` corresponden a `src/TravelCompanion.Api` y `src/TravelCompanion.Mobile`. `TA` y `TM` son los proyectos de pruebas correspondientes bajo `tests`. Ejecución local con .NET SDK 10.0.401 y PostgreSQL 17 temporal limitado a loopback, puerto libre, credenciales efímeras y esquemas de prueba. Entorno Testing, paquetes en caché, sin restauración remota, envío de correo, conexión a producción ni instalación de dependencias.

| Comprobación | Resultado final | Evidencia |
|---|---|---|
| Foco de L-63 | 57/57 | `focus63.trx` |
| Foco de L-66 en API y móvil | 69/69 y 50/50 | `focus66.trx` y `focusMobile66.trx` |
| Cliente HTTP de L-66 con transporte simulado | 4/4 | `httpGreen.trx`, separado de las suites |
| API completa | 723 correctas, 1 omitida, 0 fallos | `apiProof.trx`. La prueba de noviembre de Yuku necesita una exportación privada ausente. |
| Móvil y Shared | 849/849 y 109/109 | `mobileFinal.trx` y `sharedFinal.trx` |
| Filtro PostgreSQL | 56/56 con reutilización de conexiones y 56/56 sin ella | `pgList.log`, `pgPoolProof.trx` y `pgNoPoolProof.trx` |
| API, Shared y Worker en Release con analizadores | 0 errores y 0 advertencias | Logs por proyecto |
| Android Release, incluido AOT | 0 errores y 206 avisos XC0025 | APK y AAB locales con destino de prueba |
| Windows Release | 0 errores y 244 avisos | 206 XC0025, 36 MVVMTK0045 y 2 CS0169 |
| iOS y Mac Catalyst | Bloqueados durante la restauración local con NU1101 | Faltan referencias de ambas plataformas y paquetes de ejecución de iOS en la caché. |
| Ensayo independiente de L-78 | 8 controles correctos y 16 fallos por pasada, tres pasadas, salida 1 | `primary.trx`, `repeat.trx` y `last.trx` |

**Suites del repositorio, 1.681 correctas, una omitida y cero fallos.** Las selecciones focalizadas y las repeticiones no se suman. La comparación de nombres de método y número de casos por método con la primera entrega no mostró pérdidas. Los ensayos locales de HTTP y L-78 quedan fuera del total. El fallo de L-78 impide declarar superado el aislamiento de Cuenta aunque las suites generales pasen.

**Incidencia del entorno.** En una primera pasada de repetición de PostgreSQL, mientras compilaba Android, un proceso del servidor temporal terminó con `0xC000012D`. La conexión se interrumpió y el servidor entró en recuperación. `pgFinal.trx` registró 50 éxitos y 6 fallos y `pgNoPool.trx` registró 1 éxito y 55 fallos. La suite general de API ya había pasado. Se detuvo exclusivamente esa instancia de pruebas, que quedó en parada prolongada, mediante `pg_ctl` con cierre inmediato. Se repitieron builds, suites generales y ambas selecciones en una instancia nueva después de la compilación móvil. Al terminar no quedó ningún archivo de proceso activo en las instancias creadas para esta entrega.

**Verificación nativa pendiente.** Sin dispositivo Android ni emulador configurado disponible. La compilación no valida la apariencia, los estados de carga y error, el teclado, los textos largos, fuentes ampliadas, uso sin red, vuelta del segundo plano o la persistencia nativa. En dispositivo falta comprobar el primer vínculo, desaparición del botón al verificar, mensaje de reingreso, recuperación y ausencia de efectos tardíos en una navegación real. No se activó TalkBack, no se cambió la configuración del dispositivo y no se ejecutaron pruebas con lector de pantalla.

#### Comandos de referencia ejecutados

Se muestran los comandos agrupados. `$out` identifica la salida de cada ejecución. El lanzador inició PostgreSQL con `initdb` y `pg_ctl`, fijó `TRAVELCOMPANION_TEST_POSTGRES` únicamente para ese proceso y detuvo la instancia al salir. Los nombres de TRX de la tabla identifican cada invocación. Se omiten valores de conexión.

```powershell
$flags = @('--artifacts-path', "$out/cpu", '--verbosity', 'minimal', '-c', 'Release',
  '-p:RunAnalyzers=true', '-p:EnableNETAnalyzers=true', "-p:RestoreSources=$HOME/.nuget/packages", '-p:NuGetAudit=false')
foreach ($project in 'TravelCompanion.Shared','TravelCompanion.Api','TravelCompanion.Notifications.Worker') {
  dotnet build "src/$project/$project.csproj" @flags
}
# $project apunta al csproj de Api.Tests, Mobile.Tests, Shared.Tests o validation66/HttpProbe. $A identifica el proyecto Api.Tests.
# $filterArgs queda vacío en la suite completa o contiene --filter y la expresión correspondiente.
dotnet test $project @flags --logger "trx;LogFileName=$name.trx" --results-directory $out @filterArgs
dotnet test $A @flags --no-build --no-restore --list-tests --filter "FullyQualifiedName~Postgres"
# Repetición del filtro Postgres con la cadena de prueba original y luego con Pooling=false.

$mobile = 'src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj'
$shared = 'src/TravelCompanion.Shared/TravelCompanion.Shared.csproj'
$local = @("-p:RestoreSources=$HOME/.nuget/packages", '-p:NuGetAudit=false', '-p:TravelCompanionApiBaseUrl=https://127.0.0.1:1')
foreach ($tfm in 'net10.0-android','net10.0-windows10.0.19041.0','net10.0-ios','net10.0-maccatalyst') {
  $dst = Join-Path $out $tfm
  $extra = @()
  if ($tfm -eq 'net10.0-ios') { $extra = @('-p:RuntimeIdentifier=iossimulator-x64','-p:PlatformTarget=x64') }
  dotnet restore $mobile --artifacts-path $dst --verbosity minimal "-p:TargetFramework=$tfm" @extra @local
  if ($LASTEXITCODE) { continue }
  dotnet restore $shared --artifacts-path $dst --verbosity minimal @local
  dotnet build $mobile --artifacts-path $dst -c Release -f $tfm --verbosity minimal --no-restore -p:RunAnalyzers=true -p:EnableNETAnalyzers=true @extra @local
}
# Desde artifacts/impl03/validation78. Las dos repeticiones usaron --no-build --no-restore y otro nombre de TRX.
$env:VALIDATION78_DATA = Join-Path $PWD 'fixture-data'
dotnet test tests/Probe/Probe.csproj -c Release --artifacts-path build --verbosity minimal "-p:RestoreSources=$HOME/.nuget/packages" -p:NuGetAudit=false -p:RunAnalyzers=true --logger "trx;LogFileName=primary.trx" --results-directory evidence
```

Los filtros unen cada nombre con `FullyQualifiedName~` mediante el operador `|`.

- L-63 incluye `AdminPinEndpointTests`, `AdminReservationsPageTests`, `PinLoginEndpointTests`, `TripPlanEditorServiceTests` y `AdminInputValidationTests`.
- L-66 API incluye `CommercePlanningTests`, `FreeBuilderTrialTests.Postgres_account`, `Postgres_verified_session_cannot`, `PostgresAccountVerificationTests`, `Concurrent_otp` y `JournalServiceTests`.
- L-66 móvil incluye `PaywallViewModelContextTests` y `LocalUnlockTests`.

#### Fuentes, artefactos y estado final

El árbol al inicio de esta entrega tenía 1.068 rutas entre índice y archivos no ignorados, con 95 modificaciones sin preparar, dos intenciones de alta, 40 archivos sin seguimiento y un archivo preparado con cambios locales posteriores. Se preservaron esos cambios. Las únicas diferencias de contenido de esta entrega afectan a nueve archivos de la app o API, seis de pruebas y este informe. El archivo nuevo `TA/PostgresAccountVerificationTests.cs` queda sin preparar. HEAD y el índice coinciden con los iniciales. Sin commits.

- Copia aislada `%TEMP%/tc03-5b0bf3e5`. Huella SHA-256 de 1.048 entradas, comprobada al final en copia y árbol de trabajo, `D83604A41BAF3DA425EC9738369E6F1A0D4CC42CF42F0F85454EEA307324E5CA`. Se ordenan con `Sort-Object -Unique` los archivos de `git -c core.quotepath=false ls-files --cached --others --exclude-standard`. Se excluyen `outputs/`, `artifacts.zip`, los Excel de raíz, los informes AUDITORIA, VERIFICACION, PLAN_MEJORAS e IMPLEMENTACION con sus variantes 02, los documentos `docs/plans/figma-premium-pilot.md` y `docs/plans/free-map-pins.md` y los planes `infra/terraform/tfplan*`. Se calcula SHA-256 sobre UTF-8 de las líneas `SHA256  ruta` unidas con LF sin salto final.
- El subconjunto de las compilaciones de móvil contiene 375 archivos de `src/TravelCompanion.Mobile`, `src/TravelCompanion.Shared` y `Directory.Build.props`. Huella `6F158C73F0E74C1F404831A1049CE2F874A36F2E1C50984AB8CC85E72ACE3A6A`. Las compilaciones finales incluyen el manejo del 401. El ensayo L-78 enlaza la versión de `AccountViewModel.cs` con huella `E69B4BC48AB26888E64D0CFEF91FCDEA46A946F0F41E390BE10BFE28676E8DBA`.
- Evidencia general en `artifacts/impl03` de la copia. Pruebas iniciales, cliente HTTP y ensayo de Cuenta en `artifacts/impl03` del árbol de trabajo. Son salidas de prueba locales. Los SHA-256 siguientes corresponden a la ejecución final de cada control.

<details>
<summary>Huellas SHA-256 de binarios, pruebas y traza</summary>

```text
45734FB4DD29A7407805DBBEBA099048CDBB350BDF9A8F8A93DB6458857FFEDB  apiProof.trx
7CB67E2F8FB9F47E43A8E818BA94483887B86C739798F29B9B8FA338084E2636  TravelCompanion.Api.Tests.dll
3BCB02CFBAD98972DD84B3345CF598882F780AFFE78B668528F22B4C13184BA4  TravelCompanion.Api.dll
17D651D8492A1020D67DFDECA024F616D93D463C825A7EE9EECCF9E51F09C40B  TravelCompanion.Mobile.LogoutHarness.dll
92B6EBD0A5AC7C9D784B776258AFE8751663A6C403899600E32C51B93A68DAD4  TravelCompanion.Mobile.SyncHarness.dll
88FCD02C308175EE9CF7417D5BC3C4CB5D66316481ACCF16BDA23735DF89BBBF  TravelCompanion.Mobile.Tests.dll
652167A667E5887248A858E2EE52A11A5967C33CE08884403875DFF5327A3EF3  TravelCompanion.Notifications.Worker.dll
CE3A4E05D0EB082A9AED024A6A6E36D02224511E5E1096AE5944CEB6555FBB8C  TravelCompanion.Shared.Tests.dll
F0A916856D64A6A485CB115A99ED675CDA4620303E9ED1A11A3C9F5EFDB41763  TravelCompanion.Shared.dll
FEA9FB898533CCC7660CE51EDF84677F519715278FBE675FD6DBBEEC7676D7D0  focus63.trx
0593AC3F3B3D00C19375242B909706D6FFE23EDBC727FE55F278C9E7E9656206  focus66.trx
CABA4C76A8D5C5DF594F5E266A274CB1B255BB9DA38E672CD9B94B34A199FCC9  focusMobile66.trx
1C52ECF883297BBECC272CC4539E261824AF91B56F18774E6F46AA8E416E0091  mobileFinal.trx
EFCD40AD7CDE8341135E2283B3CE25186F89930BDEF44C18D63914AA31B15A34  android/com.yuku.travelcompanion.app-Signed.aab
56C88F7F95593D5009FB050C4728EE608593FFF393E777B6AE69E50DD91B4D76  android/com.yuku.travelcompanion.app-Signed.apk
BEB5F5E1F82A4C9FF0EE09BE40A50677CC07255DFC17333B21FB78AE417A780C  android/TravelCompanion.Mobile.dll
378FABCC687963499F593DBACD9256835FE5A62A8CA436FC0F6F665FFB2C7A77  windows/TravelCompanion.Mobile.dll
6553C3AA1F82E55BCC5BA057C8A49EA5AACE4248EA355DEB8BA5CAFFD3163DF8  windows/TravelCompanion.Mobile.exe
3116140608DED240712C21EF06405212838B6E78C88B761D15BC6079DABC497E  pgNoPoolProof.trx
7FA4949FE2B3138D18F63A8B485A301CE6B5FDEB429E1AACD98E99DA672F4E6D  pgPoolProof.trx
2381A299BB79CD286A185EFCE0A554F88ADD2519FAE96F92CED8499C1EBF3A7F  sharedFinal.trx
CE409B33CADBE3FF752BC37811C3A92EF4F9F7372CEEDEFDB994FCC1C8F4BD3F  HttpProbe.dll
A3D4A80F283D2ECD1325FF526A1E70E6C7319F3AA49EA338EEE832503D2675D4  httpGreen.trx
E917307C7FFC9B12DAB0D2CE516D6DD78FC7DE00904F5D25A22D8DD698065D35  Probe.dll
8DE62C1FED85B868CA5641949CBB7E1C063B3EEE0EB3496B507A2A0D99246F82  primary.trx
C220324CBEF4F3710A5B1755887E87BB932D550F929DA4BCCA02204556C31DD9  repeat.trx
3E687923BA0C843E8F9D078DBBE4D2B910F12D4FA95DDB7C1EBF18F9835FCAFA  last.trx
AE52FCDCD31F66D1AE567CF9767B93F4559BBE9FD75072DA852A884EEA87D3FD  primary.out
```

</details>

<a id="correccion-l78"></a>

## Tercera entrega · Corrección de L-78

17 de diciembre de 2026 · [L-78 · H-01](PLAN_MEJORAS_02.md#l-78). Base `ae7f96e71d93812bd15879f568bc8aa825e14914` con cambios previos. Alcance exclusivo de Cuenta. La segunda entrega conserva los resultados anteriores a la corrección.

### Lista de aceptación de la corrección

Registrada antes de modificar las fuentes. Cada fila de la matriz combina el control positivo con dos relevos de sesión, otro titular y otro viaje del mismo titular. Se exige alcanzar y liberar las barreras con límite de tiempo.

- [x] **L-78.a1** Demorar GET, selección, ambos archivados y ambas verificaciones antes del primer efecto local. Completar la salida real y la nueva entrada antes de liberar la respuesta.
- [x] **L-78.a2** Repetir después de Diario y de Gastos. Conservar lo ya transferido sin continuar sobre la sesión siguiente.
- [x] **L-78.b1** Verificar cero efectos tardíos en sesión, token, navegación, pestañas, limpieza, vistas, transferencias, documentos, planificador y consentimiento en los 16 relevos.
- [x] **L-78.b2** Verificar los ocho controles positivos y registrar el alcance nativo por separado.
- [x] **L-78.b3** Probar cambio de contexto durante la operación, guardado condicionado por versión, descarte de errores tardíos y regresiones de Cuenta y salida.
- [x] **L-78.b4** Repetir las suites de regresión y compilar Android sobre las fuentes finales. Conservar los bloqueos de entorno por separado.

### Resultado de L-78

**Se supera la matriz funcional de 24 escenarios.** La corrección evita que una operación iniciada en A siga actuando cuando ya se abrió otra sesión o se cambió de viaje. Se probaron un titular distinto y otro viaje del mismo titular. Se conserva el comportamiento normal cuando el contexto sigue vigente. La prueba automatizada cubre el bloqueo observado en la segunda entrega. Queda pendiente observarlo en un dispositivo.

**Diferencia entre las mediciones.** Repetí el ensayo original sin cambios. Tras corregir el producto marcó 20/24. En los cuatro casos restantes la barrera se detiene dentro de `GetService`, al resolver Gastos o Planificador. El contador original se incrementa al volver de la espera. Registra como llamada tardía una resolución que empezó antes de salir. La adquisición del servicio y la ejecución del método son pasos distintos. El código vuelve a comprobar la sesión entre ambos.

Para contrastar esa explicación se conservó el ensayo original y se hicieron dos comprobaciones independientes. Se mantuvieron los 24 casos, los límites de tiempo, los puntos de espera y todas las aserciones. Cada variante se ejecutó sobre la base previa y dos veces sobre la corrección.

| Qué registra el ensayo | Antes | Después, primera pasada | Después, repetición |
|---|---:|---:|---:|
| Original, registro al volver de la barrera dentro de la resolución | 8/24 | 20/24 | 20/24 |
| Inicio de la resolución, solo se modifica el instante del registro en el ensayo | 8/24 | **24/24** | **24/24** |
| Entrada efectiva en los tres métodos, mediante marcas en copias locales de prueba | 8/24 | **24/24** | **24/24** |

Las nueve pasadas alcanzaron 24 barreras cada una. Se contrastaron 48 líneas normalizadas por pasada con sus TRX. Las únicas marcas adicionales del original final son dos `called-expenses` y dos `called-planner`. Las otras dos variantes finales dan trazas idénticas. La variante que mide el inicio utilizó los 79 archivos de origen sin instrumentar, comparados por SHA-256 con los del árbol final. La variante que mide la invocación confirma que no se inició el método siguiente.

| Punto retenido | Control vigente | Otro titular | Mismo titular, otro viaje |
|---|---|---|---|
| GET de Cuenta | Actualiza cuenta, viajes y consentimiento | Sin efectos | Sin efectos |
| Seleccionar viaje | Guarda la selección y navega una vez | Sin efectos | Sin efectos |
| Archivar el viaje actual | Rota sesión y recarga sin viaje activo | Sin efectos | Sin efectos |
| Archivar otro viaje | Actualiza la lista sin rotar sesión | Sin lectura tardía | Sin lectura tardía |
| Verificar correo propio | Guarda la sesión verificada y recarga | Sin efectos | Sin efectos |
| Vincular un viaje a otro titular | Transfiere archivos y descarta la vista previa | Sin efectos | Sin efectos |
| Después de Diario | Continúa con Gastos y Planificador | Se detiene tras Diario | Se detiene tras Diario |
| Después de Gastos | Continúa con Planificador | Se detiene tras Gastos | Se detiene tras Gastos |

En los 16 relevos se completó la salida con `SessionLogoutService`, se comprobó el intento de revocación y se inició la sesión siguiente antes de liberar la respuesta. Se contrastaron token y perfil tras reabrir el servicio, versión, pestañas, rutas, pendientes, documentos, vistas, consentimiento y datos de ambas sesiones. Lo transferido antes de salir se conserva. Se descartan los efectos locales pendientes. Esto no revierte operaciones ya confirmadas por el servidor ni equivale a una transacción de archivos.

### Cambios y regresiones permanentes

- `M/ViewModels/AccountViewModel.cs:51-93,140-236,265-291` captura usuario, viaje opcional y versión antes de esperar. Vuelve a comprobarlos tras leer el token, confirmar, llamar a la API, resolver cada servicio, transferir, limpiar y guardar. Comprueba también las respuestas de recarga y descarta errores obsoletos. La selección exige el viaje solicitado y el titular original.
- `M/Services/AuthSessionService.cs:186-243` guarda con `SaveIfCurrentAsync` y devuelve la versión exacta publicada dentro del bloqueo. Si cambia mientras se escribe el token, o se cancela, se descarta la credencial provisional. Si vuelve a cambiar justo después de publicar, la operación previa ya no puede navegar ni actualizar pestañas.
- `M/Services/SessionLogoutService.cs:42-100` comprueba la versión al adquirir el bloqueo y entre limpiezas. `DayPlannerStore.cs:64-78` vuelve a comprobar el contexto de origen después de esperar. `JournalStore.cs:490-524` comprueba la sesión entre escrituras. `AnalyticsConsentService.cs:5-22` dirige la respuesta al titular consultado. El alcance se limita al aislamiento de Cuenta. No se modificó la política de consentimiento pendiente de L-67.
- Hay 25 casos nuevos de regresión dentro de la suite móvil. `TM/AccountViewModelContextTests.cs` añade 22 sobre respuestas y errores, confirmaciones, reentrada con iguales identificadores, cancelación, cambio tras publicar y recarga posterior. `TM/DayPlannerStoreTests.cs:142`, `TM/SessionLogoutCoordinatorTests.cs:20` y `TM/JournalStoreTests.cs:292` añaden un caso cada uno para descartes y limpiezas en espera y cambio de viaje durante la copia de una foto. Estos 25 casos y el ensayo de 24 tienen alcances distintos.

### Ejecución y límites

| Prueba o compilación final | Resultado |
|---|---|
| Selección focalizada de Cuenta, sesión, almacenes y compra | 73/73 |
| Mobile.Tests | 874/874 |
| Shared.Tests | 109/109 |
| Api.Tests con PostgreSQL 17 temporal | 723 correctas, cero fallos y una omitida por falta de la exportación privada de noviembre de Yuku |
| Shared, API y Worker en Release | Sin errores ni avisos |
| Android Release con AOT | 0 errores, 206 avisos XC0025 |
| Windows Release | 0 errores, 206 XC0025, 36 MVVMTK0045 y 2 CS0169 |
| iOS y Mac Catalyst | NU1101 en restauración por referencias y paquetes de ejecución ausentes de la caché local |

**Regresión completa del repositorio, 1.706 pruebas correctas, cero fallos y una omitida.** La selección focalizada está incluida en las suites. Los ensayos de intercalación se cuentan por separado. Se comparó el número de casos por método con la segunda entrega. Se conservan los casos anteriores y se añaden 25 al proyecto móvil.

Se usaron .NET SDK 10.0.401, las opciones Release con analizadores y los comandos de la segunda entrega en la copia `%TEMP%/tc04-82fcd499`, con salidas en `artifacts/impl04`. Restauración desde caché local. El filtro adicional de `dotnet test` fue `FullyQualifiedName~AccountViewModelContextTests|FullyQualifiedName~Queued_link_discard|FullyQualifiedName~Queued_account_reset|FullyQualifiedName~AuthSessionAtomicTests|FullyQualifiedName~PaywallViewModelContextTests|FullyQualifiedName~Link_stops_before_copying`. La suite general de API se ejecutó una vez con PostgreSQL local aislado y se verificó la parada de la instancia. Se incluyen las regresiones existentes. No se implementó ni se abrió trabajo de otro lote.

Para repetir la matriz desde cada directorio `artifacts/impl03/validation78{,-resolution-start,-instrumented}/recheck-{red,final}` se usó el comando siguiente con un nombre de TRX distinto por pasada. `red` recompila la base anterior, `first` recompila el candidato y `second` añade `--no-build --no-restore` en el mismo directorio final.

```powershell
$env:VALIDATION78_DATA = Join-Path $PWD 'fixture-data'
dotnet test tests/Probe/Probe.csproj -c Release --artifacts-path build --verbosity minimal "-p:RestoreSources=$HOME/.nuget/packages" -p:NuGetAudit=false -p:RunAnalyzers=true --logger "trx;LogFileName=$name.trx" --results-directory evidence
```

Evidencia local ignorada por Git. [Ensayo original](artifacts/impl03/validation78/recheck-final/evidence/first.out) · [Registro al comenzar la resolución](artifacts/impl03/validation78-resolution-start/recheck-final/evidence/first.out) · [Entrada real en métodos](artifacts/impl03/validation78-instrumented/recheck-final/evidence/first.out) · [Cambios de instrumentación](artifacts/impl03/validation78-instrumented/recheck-final/evidence/instrumentation.changes). Los casos permanentes se ejecutan con Mobile.Tests en un clon con los cambios de esta entrega.

**Cobertura nativa pendiente.** ADB mostró cero dispositivos y el emulador no listó AVD. El ensayo usa el coordinador real de salida y almacenes locales con API, Shell, notificaciones, preferencias y credenciales simuladas. No se certifican navegación nativa, suspensión y reanudación, pérdida de red en dispositivo ni almacenamiento real de credenciales. No se activó TalkBack ni se modificaron ajustes del sistema.

### Huellas y alcance final de L-78

Se aplicó el método de huellas de la segunda entrega. Coinciden los 1.049 archivos del candidato entre la copia y el repositorio. SHA-256 `6CD3B4BAD77A0FDBB560A7DBB0C33ADBD08E1E44D8EAAC12C4CEFE0D417D85F7`. Subconjunto móvil y compartido de 375 archivos `7AC3F20AF4D268C40CCBBE926D28EC28265BDA87497B8BA92F18D3FAE38C3D09`. `AccountViewModel.cs` queda en `B69D78154578E6CE04B9EF525A9785C685E218B9598FD35F5EF57A1EB63CB3E4`. Se modificaron seis archivos de la app móvil y ocho de pruebas, incluido el nuevo `AccountViewModelContextTests.cs`, más este registro. Sin cambios en HEAD, índice, backend, contratos ni dependencias. Se comprobó `git diff --check` y `git diff --cached --check`.

<details>
<summary>SHA-256 de los artefactos de la corrección</summary>

```text
AA30DA883EACC06D665ABC3BB36030854F2EFEB98C7BB8C79A1B1913DA6600C5  apiFinal.trx
F9FDE87B156576BA7DA34AE1911BEE097C51EB184C857C024987861B1117B7F3  TravelCompanion.Api.Tests.dll
F40A56659C2CA6D3E57C339CBE0C9DF739B0BCB16EAB617079BCD823207DA790  TravelCompanion.Api.dll
BA49A6704A3D332D145C1BDC7F8A9EDCEE12CED128A62A96950A3C9D2E792B54  TravelCompanion.Mobile.LogoutHarness.dll
E9A2B21666AFE229F37858D49E05DDBB862B9B615C59390068AA2D5C880BFCC1  TravelCompanion.Mobile.SyncHarness.dll
354D1B2986B28547EEB7C85D8689216B95374148A3CE39AB798C972E4471198F  TravelCompanion.Mobile.Tests.dll
384839EE27214F0325C934362201CD5A2752CF2D68A830845B618B5E27FBCFA8  TravelCompanion.Notifications.Worker.dll
0CB55DE48600DEA9073338DD5B514646552839DA14E60BEB035C46F1A9402A62  TravelCompanion.Shared.Tests.dll
A91531644F79C681A0F84519277F7E0C6084C1AC899346A6167C87220309A9BC  TravelCompanion.Shared.dll
03119BCF8B56A6F2AE5DC5101CC8954EBC8520748CA0DCE9E88D07822708B856  focus78.trx
60DDECA11A42BD0708AD149385B3DBBD660436C812C120031346DAE4B9A63B4B  mobileFinal.trx
899FB4E102AA7E2854387083AAD3217265A6EE4F2C072E07A3C71B61EF9181DE  android/com.yuku.travelcompanion.app-Signed.aab
E238E7319A7AD110A2E807592B27AA65B75CC91581666FF2BC79EE0A3215FA26  android/com.yuku.travelcompanion.app-Signed.apk
663B1A3D6CD426D8DC37982B08F3A39E53CBD635C79707EDC58F0FE7D2A538BE  android/TravelCompanion.Mobile.dll
78BA88FCD20ED3DED93628A238503BD78A2BFCBA2CC7C3E7AE0B2C519A319A01  windows/TravelCompanion.Mobile.dll
6553C3AA1F82E55BCC5BA057C8A49EA5AACE4248EA355DEB8BA5CAFFD3163DF8  windows/TravelCompanion.Mobile.exe
F8477F571E2526CCFC1FFC1BD992EEDB50F1607194DC1AE742B0F8E45FF98D6C  sharedFinal.trx
EA49A2AB26D6C8784534340DAAC2AD4CEA92D406613AA7178A95FAD4C9B7AD60  validation78/recheck-red/evidence/red.trx
C570FF59FB68081040319E105F7009111A3597F9A39D1C1A07E56712C00EA583  validation78/recheck-final/evidence/first.trx
8FB72CE23AC381BB1400363A76B58384267EBCF03E2816103D8570B91D3F4BDD  validation78/recheck-final/evidence/second.trx
653FF708F03C0BD47F41E501212482D6D60C5DE4998B33D3F6E8A50CA6F1795E  validation78/recheck-final/build/bin/Probe/release/Probe.dll
01901677E76E227E17DB399D7ED2BB2F9490D93751149DF731411FA9458FD511  validation78-instrumented/recheck-red/evidence/red.trx
F58B989C9763E2533BD66AF43B8592AEC8C85AA2C492A6E39A0417FFB41DADBD  validation78-instrumented/recheck-final/evidence/first.trx
A01AC30B8EEE6E0BE8015E81D6DD4F5AE110FB43360BD2EF4553E91B60BF96BB  validation78-instrumented/recheck-final/evidence/second.trx
CF3E8E15CE21C05412BBCA344015538E8CC35D45CDA677A5BBE71C708ACC0AB4  validation78-instrumented/recheck-final/build/bin/Probe/release/Probe.dll
7E2BA429FDB62E736CED2D1BBD0E366B3E2BB9242A76773DA97D9B024DB6E561  validation78-resolution-start/recheck-red/evidence/red.trx
DF95C8E6152B48DD000574C7325573656D516D6A5C13324AAD7EDBDF19856DBF  validation78-resolution-start/recheck-final/evidence/first.trx
386A449400498B01C52050858465DA275DCDC9D5DBF62086D5399F2E558F65B3  validation78-resolution-start/recheck-final/evidence/second.trx
BA0B369EE7510138BAAAA032DA374B7C5CB1966DEA9646F4D51EBB4CF30290C7  validation78-resolution-start/recheck-final/build/bin/Probe/release/Probe.dll
```

</details>

<a id="correccion-l67"></a>

## Cuarta entrega · L-67 y regresión de L-78

17 de diciembre de 2026 · [L-67 · CTA-02](PLAN_MEJORAS_02.md#l-67) y [L-78 · H-01](PLAN_MEJORAS_02.md#l-78). Base `ae7f96e71d93812bd15879f568bc8aa825e14914` con cambios previos. Se registran los criterios antes de editar las fuentes.

- [x] **L-67.a1** Cuenta. Demorar el GET positivo y retirar sin red. Descartar respuestas anteriores a la decisión, incluso si llegan después del acuse.
- [x] **L-67.a2** Aislar preferencias, captura y cola entre titulares. Cambiar idioma, salir, entrar con B y volver a A tras recrear los servicios. Comprobar que la negativa sigue vigente.
- [x] **L-67.a3** Interrumpir capturas y envíos al retirar. No reanudar un lote ni borrar eventos de B. Probar esperas y fallos de almacenamiento.
- [x] **L-67.b1** Reintentar el PUT del titular correcto al reconectar o volver a entrar, con pérdida de acuse y repetición. Verificar GET e ingesta en PostgreSQL.
- [x] **L-67.b2** Solo una aceptación expresa posterior puede volver a habilitar eventos. Comprobar que nunca reaparecen eventos anteriores.
- [x] **L-78.r1** Repetir las ocho operaciones con sesión vigente y los 16 relevos, con el ensayo original y los dos controles de medición ya documentados.
- [x] **L-67.r1** Ejecutar regresiones y compilación Android sobre las fuentes finales. Registrar evidencia, limitaciones y estado de Git.

### Resultado de L-67

**La retirada se aplica en el dispositivo antes de esperar a la red.** Se guarda por titular y sobrevive a salida, reinicio y cambio de idioma. La API sigue usando el PUT existente. Mientras falta el acuse solo se reintenta desactivar. Tras el acuse la negativa se mantiene, incluso si llega una lectura positiva anterior. Para habilitar la analítica hay que activarla explícitamente y recibir confirmación. Si se intenta aceptar durante una retirada pendiente, la app reintenta primero la retirada y solicita volver a intentarlo. Nunca transforma ese reintento en una aceptación.

| Momento | Comportamiento y evidencia en la app móvil |
|---|---|
| Entrada y lectura de Cuenta | `M/ViewModels/AccountViewModel.cs:21-23,40-50,86-97,234-239,270-309` recupera la opción local, captura la decisión antes del GET y descarta respuestas obsoletas. Tras cambiar de titular vuelve a leer la opción del titular activo. Los avisos de falta de confirmación están en `M/Localization/AppResources{.es,}.resx:217-218`. |
| Desactivar o volver a aceptar | `M/Services/AnalyticsConsentService.cs` persiste estado y revisión en una sola preferencia por titular. Una lectura inicial puede reflejar un permiso del servidor. Una negativa local solo se levanta por acción expresa confirmada. Una aceptación de resultado incierto queda desactivada localmente y el siguiente reintento pide desactivar. |
| Retirada pendiente | `M/App.xaml.cs:38-46` y `M/Services/ProductAnalyticsQueueService.cs:23-123` reintentan al iniciar, activar la ventana, recibir conectividad o cambiar de sesión. También se reintenta al abrir Cuenta. Los PUT se serializan. Se comprueba titular, versión de sesión y revisión antes del envío y al recibir el acuse. Un token ausente, una respuesta HTTP fallida o un corte de red dejan pendiente la decisión. |
| Captura y envío | `M/Services/ProductAnalyticsTracker.cs:16-28` comprueba el permiso antes de consultar los datos del dispositivo. `M/Services/ProductAnalyticsQueueService.cs:124-199` vuelve a comprobarlo tras las esperas, al encolar y antes de emitir. Una retirada solicita cancelar el envío en curso. Cada lote queda vinculado al permiso que lo originó. |
| Almacenamiento | La cola está cifrada y separada por titular. `M/Services/OfflineCacheService.cs:205-220` usa una ruta independiente del idioma. La purga de A no toca B. Si un archivo no se puede borrar, su revisión anterior impide que se reenvíe al volver a aceptar. |

**Límite de la garantía.** Una retirada sin red todavía no es visible para el servidor. Un envío ya recibido no se puede retirar desde el cliente. `A/Services/ProductAnalyticsService.cs:32-55` exige el permiso conocido por el servidor y la marca del evento al ingerir. Después de una nueva aceptación, es esta instalación la que descarta su cola anterior. No hay versionado entre dispositivos ni una comprobación nueva en la API que impida que otro cliente reenvíe un evento antiguo tras una aceptación posterior. No se modificaron los eventos de negocio, los contratos ni la base de datos del producto.

### Pruebas específicas de L-67

- `TM/AnalyticsConsentTests.cs` aporta cuatro casos. GET demorado antes y después del acuse, desconexión de A, paso a B, idioma, recreación de servicios, reingreso de A con otra credencial, purga fallida y nueva aceptación. Los dobles de Cuenta se sustituyeron por los servicios reales de decisión y cola en el proyecto de pruebas móvil.
- `TM/AnalyticsConsentRaceTests.cs` aporta ocho casos. Se retuvo la lectura de la cola, su escritura, la lectura del token y el envío. También se demoró una aceptación seguida de retirada, se cambió de titular antes y después del PUT y se simuló la pérdida de respuesta con reconexión. Se usaron barreras con tiempo límite y liberación garantizada.
- Ensayo adicional en tres procesos con `pwsh -NoProfile -File artifacts/impl05/neutral/run.ps1`. Pasaron 41 + 15 + 9 comprobaciones. Se usaron el capturador real, la cola real y archivos cifrados reales en una carpeta aislada. El transporte, las preferencias, la credencial protegida y las señales del dispositivo se simularon. Siete intentos de captura bloqueados no consultaron versión ni plataforma. Las capturas en ES y EN compartieron un archivo por titular. El archivo de B conservó su contenido y SHA-256 tras retirar A y reiniciar. B recuperó dos eventos propios. A solo envió uno nuevo después del acuse y su aceptación explícita. [Resultados y huellas locales](artifacts/impl05/neutral/evidence/c72c74af3a7d4bc8a0280de54a29fd6c/results.sha256).
- `TA/FreeBuilderTrialTests.Account.cs:45-157` verifica con HTTP y PostgreSQL el rechazo sin sesión, la retirada de A con el primer acuse descartado, el PUT repetido, la lectura y la ingesta. En la prueba de dos titulares los cuatro envíos devolvieron 0, 0, 1 y 1 eventos aceptados. Los dos eventos de A rechazados durante la retirada siguieron ausentes de la base tras volver a aceptar. B mantuvo el suyo y A solo aportó su evento nuevo.

### Repetición de L-78

Se repitieron los mismos 24 escenarios de la tercera entrega, dos veces por variante. Las seis pasadas alcanzaron las 24 barreras. Las 48 líneas normalizadas de cada traza coinciden con la correspondiente a la corrección anterior. En las variantes sin instrumentar se cotejaron 79 fuentes con el repositorio. La sonda comprueba ahora también el permiso efectivo de B. Se conservó la comprobación histórica. [Ajustes de dependencias del ensayo](artifacts/impl05/validation78/recheck-final/evidence/dependency-changes.json).

| Variante | Primera | Repetición | Lectura |
|---|---:|---:|---|
| [Registro original](artifacts/impl05/validation78/recheck-final/evidence/first.out) | 20/24 | 20/24 | Persisten las cuatro marcas conocidas por contar una resolución de servicio iniciada antes del relevo. |
| [Inicio de resolución](artifacts/impl05/validation78-resolution-start/recheck-final/evidence/first.out) | 24/24 | 24/24 | Ocho controles vigentes y 16 relevos sin efectos tardíos. |
| [Entrada efectiva a los métodos](artifacts/impl05/validation78-instrumented/recheck-final/evidence/first.out) | 24/24 | 24/24 | No se inició la transferencia siguiente. Se preservaron datos y consentimiento. |

Las operaciones cubren GET, selección, ambos archivados, verificación propia, vínculo y las dos pausas entre transferencias. Se comprobó tanto otro titular como el mismo titular con otro viaje. Las cuatro marcas del registro original se explican en la [tercera entrega](#correccion-l78).

### Compilación, regresiones y alcance de la cuarta entrega

| Ejecución | Resultado | Evidencia |
|---|---|---|
| Selección de Cuenta, consentimiento, sesión y compra | 69/69 | `focus67.trx` |
| Consentimiento mediante API y PostgreSQL | 2/2 | `ingestion67.trx` |
| Mobile.Tests | 886/886 | `mobileFinal.trx` |
| Shared.Tests | 109/109 | `sharedFinal.trx` |
| Api.Tests | 724 correctas, cero fallos, una omitida por falta de la exportación privada de noviembre de Yuku | `apiFinal.trx` |
| API, Shared y Worker en Release con analizadores | Sin errores ni avisos | Logs de los proyectos |
| Android Release con AOT | Sin errores y 206 avisos XC0025 | APK y AAB de prueba |
| Windows Release | Sin errores y 244 avisos | 206 XC0025, 36 MVVMTK0045 y 2 CS0169 |
| iOS y Mac Catalyst | Restauración bloqueada con NU1101 | Faltan referencias de ambas plataformas y paquetes de ejecución de iOS en la caché local |

**La regresión completa del repositorio dejó 1.719 pruebas correctas, cero fallos y una omitida.** Los filtros, la sonda de 65 comprobaciones y la matriz de L-78 se informan aparte para evitar contar casos dos veces. Al comparar las suites con las de la tercera entrega por método y número de casos, se conservaron los anteriores y se añadieron 12 al proyecto móvil y uno al de API.

**Comandos y entorno.** Se ejecutaron los comandos Release de la segunda entrega en la copia aislada `%TEMP%/tc05-4218456d` con salidas en `artifacts/impl05`, SDK 10.0.401, paquetes locales y analizadores habilitados. Los filtros adicionales de `dotnet test` sobre los proyectos móvil y API fueron `FullyQualifiedName~AnalyticsConsent|FullyQualifiedName~AccountViewModelContextTests|FullyQualifiedName~PaywallViewModelContextTests|FullyQualifiedName~Queued_link_discard|FullyQualifiedName~Queued_account_reset|FullyQualifiedName~Link_stops_before_copying` y `FullyQualifiedName~FreeBuilderTrialTests.Postgres_account_consent`. Se ejecutaron también las tres suites completas sin filtro. PostgreSQL 17 temporal limitado a loopback se detuvo al terminar. No se usaron datos de producción, recursos externos ni paquetes nuevos.

Se repitió el comando de la tercera entrega para `tests/Probe/Probe.csproj` en las tres carpetas `artifacts/impl05/validation78{,-resolution-start,-instrumented}/recheck-final`. La primera pasada compila en Release y la segunda usa `--no-build --no-restore`. Los datos se redirigieron a `fixture-data`. Los archivos enlazados en esta sección son evidencia local ignorada por Git.

**Verificación nativa pendiente.** ADB mostró cero dispositivos y el emulador no listó AVD. Se comprobaron los recursos en español e inglés. Queda por observar el interruptor, los avisos, la falta de red y la reanudación con almacenamiento protegido y conectividad reales. No se activó TalkBack ni se modificaron ajustes del sistema.

### Huellas y estado de Git de L-67

Mismo método de huellas de la segunda entrega. Los 1.051 archivos de entrada coinciden entre la copia y el repositorio. SHA-256 `3810621525D5F4CC17A2237C90796ECD2B89F3795409A522E5288539FF106D01`. Para las 375 entradas móviles y compartidas, `3CAF52EA1E53F6CA9EA5050B5E781476E86D6292EF8823A4FB5BE213059E2226`. Se comparó el contenido con las 1.070 rutas iniciales. Cambiaron ocho archivos móviles y nueve de pruebas, incluidos dos nuevos, más este informe. Se comprobaron `git diff --check` y `git diff --cached --check`. Se mantienen los cambios anteriores, el índice y HEAD. Sin commits.

<details>
<summary>SHA-256 de binarios y resultados de esta entrega</summary>

```text
97856490B13FEBD416266359D4D52B70DDDFB55B4C61A5A5D7DFA0FFD9FDC3C5  apiFinal.trx
37C64F13E7B0D033AC8647A71818B83834E8166C5ACB6031416BF0046567E09D  TravelCompanion.Api.Tests.dll
D7AC66091C2CF6867A196915F8669FD65B9404DB7FA4E98A8E49D1D1FE7B6F6B  TravelCompanion.Api.dll
BF882547E6D5DCC41B31E3646567A22B941CD7E5222CABCF88C98A8EC3574BBB  TravelCompanion.Mobile.LogoutHarness.dll
3809A786F7DC5431625807E1D88FA848C5C564612F5AAD0B9C05925CBA839014  TravelCompanion.Mobile.SyncHarness.dll
D83A68D7FA392841C261B8E637506DD06A13614F6C8F19EA0BA1DB2DB29E548A  TravelCompanion.Mobile.Tests.dll
1988312583D7C8BB3C61F53499196B84B5CE68B65FCBA018DB28B7A9D86FEA99  TravelCompanion.Notifications.Worker.dll
A5CF18F35088821A6995EF6EC949AF89AF79CF0F3FDFBF711826454A93A015B7  TravelCompanion.Shared.Tests.dll
32B820D9E6663B1CE7E1A2783E10C72137486B943D660B70C9530E1818E04CB1  TravelCompanion.Shared.dll
6137D10268EBF8F4CC29D35960823E4F01126EE5AAFEC68B7D0795C8F5AB3E96  focus67.trx
5D50A8174DCC45A49E43FAC74A64289B1971A953B9845F3D7E15EA64F98B1A0B  ingestion67.trx
D6252D5A88A097A67B90807105A401818555A80D315C02BEC1CEA85ABBBEF1DF  mobileFinal.trx
95DB6C422C888A10B37206E6DF66555A8D7249516CA989E00FAE981F5659AD1A  android/com.yuku.travelcompanion.app-Signed.aab
D89148BDD65E2F8E912001D6C755268808ECB8500ECD08B56C29694C414339BB  android/com.yuku.travelcompanion.app-Signed.apk
9453DBCCDED0C68411AA553132430ED0ADC766F27533F5230BE287CFED3536BB  android/TravelCompanion.Mobile.dll
ACBAC3ABB03692E2E409D9A4655C6A77BB451126DF188B43307D0DA97B59A4FD  windows/TravelCompanion.Mobile.dll
6553C3AA1F82E55BCC5BA057C8A49EA5AACE4248EA355DEB8BA5CAFFD3163DF8  windows/TravelCompanion.Mobile.exe
9F6CB6BFA5394124C7652771046B988B91FBE9EC4DD5EBC8A63801CDC8C4AB44  sharedFinal.trx
544FC6EFD36767CEF1DFDDF8DC53301FAEBD3045939916129DE71A92AE3D1171  validation78/recheck-final/evidence/first.trx
3C3DFB0DB76560698000810BF669A0F50D920987519E71C90EB301D7D9AF8F73  validation78/recheck-final/evidence/second.trx
269A2DA07E21B15FC461156D08A9E66F59E08EAEE7123540920260F414D697A9  validation78/recheck-final/build/bin/Probe/release/Probe.dll
8D0FBEEBA46D8689505BF5423787156CE154C4CA04753A708EE7496A956F7CB9  validation78-instrumented/recheck-final/evidence/first.trx
8169E262ADBB1DEF717B2B44F86FE27944E3B33B73B619AA9A97B0147263C50B  validation78-instrumented/recheck-final/evidence/second.trx
AE044EDBFB771758BD664126AF701E6009D82DFCEE71D2D9D7702C6D04BF8204  validation78-instrumented/recheck-final/build/bin/Probe/release/Probe.dll
81D602B3A2DD4A1E0BF789757264E36F5C2C1FBFC6AF6D7A74A928C82B645B8C  validation78-resolution-start/recheck-final/evidence/first.trx
EC6C1B7FA80776F21AD2825A1FA1FFE476060C26F4F1BA017CD43D55A52D7310  validation78-resolution-start/recheck-final/evidence/second.trx
CF67AB1BB79549F05CD6DCE25039DB4C183743F99BB8C3AACEFD426AFB248A40  validation78-resolution-start/recheck-final/build/bin/Probe/release/Probe.dll
F8269C5E93813F1BC0E5A27B69B8F0344A1FE41A953A0D4077CEF99F26C7F4E5  neutral/build/bin/Neutral/release/Neutral.dll
E2BDACB196734FEF3C62F403070B3A29A159EC47CED9DE6CC14D7DE0EBC95B24  neutral/evidence/c72c74af3a7d4bc8a0280de54a29fd6c/sources.sha256
CEC128EB9B5FAB062BCF05E45223EC387EDDC2494004EFBEE22C543EBF844872  neutral/evidence/c72c74af3a7d4bc8a0280de54a29fd6c/withdraw.log
6B920641B438A68548FBF95BEDC4239DD72E9CCADDE3BC15C55B72F86F209616  neutral/evidence/c72c74af3a7d4bc8a0280de54a29fd6c/retry.log
11FE2A150FFBA43D13A368468645D2DED45FF42E4CCE7991C6FCAFF11CD80E61  neutral/evidence/c72c74af3a7d4bc8a0280de54a29fd6c/grant.log
```

</details>

<a id="integracion-02"></a>

## Quinta entrega · Controles para integrar y empezar pruebas

17 de diciembre de 2026. Punto de partida anterior a las correcciones en esta entrega. Rama `main`, HEAD `ae7f96e71d93812bd15879f568bc8aa825e14914`, 109 archivos con diferencias de trabajo, 44 no seguidos y un documento de diseño previamente preparado. Se registraron huellas de 1.072 rutas, estado e índice. No publicar ni incorporar ese documento de diseño.

| Control | Recorrido y aceptación | Prueba prevista | Estado al cierre |
|---|---|---|---|
| L-62.a | Crear viaje sin registro. Rechazar instalación ausente o inválida, conservar PIN y aislar dos instalaciones y reentrada | HTTP y PostgreSQL | Aprobado por HTTP y PostgreSQL |
| L-62.b | Vincular, recuperar, repetir código y dar de baja sin reutilizar identidad ni datos ajenos | TA y L-66 | Aprobado con identidades sintéticas |
| L-64.a | Delimitar vigencia, copias, exposición e invalidación sin imprimir valores | Revisión local y decisión de infraestructura | Indicios confirmados. Vigencia e historial pendientes de infraestructura |
| L-64.b | Excluir planes, estados y variables de futuras entregas, conservar originales locales | Índice, copia aislada y reglas de exclusión | Índices y exclusiones aprobados. Copias históricas pendientes |
| L-68.a/b | Mantener guardia de demo y alcance de guardado, conservar pendientes elegibles sin bucles | HTTP y almacenamiento local | Aprobado en API y lógica. Avisos por ver en dispositivo |
| L-69.a | Impedir que una lectura fallida o una escritura directa destruya contenido cifrado | Clave, corrupción y cancelación, comparar bytes | Aprobado con archivos reales |
| L-69.b | Recuperar con la clave correcta tras reiniciar y cambiar idioma o cuenta | Caché real con dependencias simuladas | Aprobado con clave simulada |
| L-70.a/b | Mantener denegaciones efectivas al reabrir sin red. Renovar solo el acceso correspondiente y conservar datos propios | Gastos, catálogo, permisos de sesión y viaje | Aprobado en lógica. Reanudación nativa pendiente |
| L-71.a/b | Editor y reintento tras perder respuesta, reapertura, doble toque y nueva intención sin cruce de ámbito | TM y TA, regresión L-55 | Aprobado para alta. Reapertura nativa pendiente |
| L-79.a/b | Encolar evento de agenda, invalidar o reemplazar contexto, publicar solo el válido | Despacho diferido en TM y revisión nativa | Aprobado en despacho simulado. UI pendiente |
| L-80.a/b | Crear viaje, vacío, recuperación, idioma y marcadores | Mapa Free en Release, dispositivo o emulador | API y lógica aprobadas. Prueba nativa pendiente |
| L-83.a/b | Dos viajes con permisos distintos. Mantener el acceso correspondiente a Hoy, detalle, alta y valoraciones | TA, titulares y combinaciones de permisos | Aprobado por HTTP en las cuatro rutas |
| L-84.a/b | Caducidad con lista abierta, reanudación, detalle y exportación. Conservar reservas propias y otros pases | Política local, proyecciones y dispositivo | Aprobado con reloj de prueba. Recorrido nativo pendiente |
| L-88.a/b | Evitar datos privados en excepciones SQL y del modelo. Preservar contexto técnico seguro | Marcadores sintéticos y proveedor local | Aprobado en emisores y proveedor local |
| L-89.a/b | Adjuntar, cambiar de ámbito y terminar sin modificar ni borrar datos de otro viaje | Pausas entre las operaciones y cambio de contexto | Aprobado en almacenes. Selector nativo pendiente |
| L-91.a/b | Evitar reutilizar CSV entre viajes y sesiones, delimitar limpieza | Archivos independientes y receptor nativo | Aislamiento de archivos aprobado. Receptor y caducidad nativa pendientes |
| INT.1 | Conservar L-63, L-66, L-67 y L-78. Reproducir el candidato con todas sus dependencias | Compilaciones, regresiones, matriz de Cuenta y Git | Aprobado para el candidato indicado |
| INT.2 | Comprobar qué funciones están activas, separar integración, pruebas y lanzamiento. Mantener IDs y señalar condiciones externas | Configuración, plan y revisión de cierre | Aprobado para la ronda interna. Publicación excluida |

### Decisión y alcance del candidato

**Apto para integrar el conjunto verificado sin ampliar el acceso al repositorio y empezar pruebas internas con datos sintéticos.** El usuario eligió demo Free y viajes con PIN, sin ventas ni envíos reales. Ya empezó la verificación por HTTP. La navegación en dispositivo es el próximo recorrido de QA. No se realizó un despliegue. Los requisitos de acceso público y datos reales continúan separados en [el plan actualizado](PLAN_MEJORAS_02.md#salida).

Se revisaron las 40 fichas que figuraban debajo de los primeros diez lotes. Se descontaron L-63, L-66, L-67 y L-78 por la evidencia anterior. Se revisaron las 36 restantes según su capacidad de afectar a esta ronda. Los 16 trabajos de mejora o con disparador futuro están en el [plan](PLAN_MEJORAS_02.md). L-65, L-72, L-73, L-75, L-86, L-92 y L-97 siguen sujetos a las funciones que se habiliten. Quedan fuera libros reales, cobros, notificaciones reales y datos de personas.

### Qué se corrigió y cómo se verificó

| ID | Cambio y prueba de aceptación |
|---|---|
| L-62 | `AuthController.LoginWithPin` valida el identificador de instalación antes de abrir una sesión Free. `FreePreviewAccountService` separa identidades por instalación y `DatabaseSeeder` deja de crear la identidad compartida. `FreeBuilderTrialTests.Isolation` cubre falta de identificador, formato, blanco, reentrada, dos instalaciones, código, vínculo, baja y acceso por PIN. No hay registro personal para abrir la demo. |
| L-68 | La guardia conserva el rechazo de diario, entradas y gastos Free, con preparación limitada al viaje propio seleccionado y vigente. `JournalStore` y `ExpenseStore` evitan envíos y reintentos incompatibles. Conservan notas y gastos en el dispositivo y sincronizan si después el mismo titular y viaje obtienen permiso. Los dos ensayos móviles fallaban antes por llamadas remotas. Se corrigieron las sesiones simuladas de gastos que esperaban acuses positivos bajo un permiso incompatible con la API. Se mantuvieron los ensayos Free y se agregaron pruebas de la transición de acceso. |
| L-69 | `OfflineCacheService` distingue ausencia, fallo de autenticación y cancelación. Antes de reemplazar un archivo personal valida el original bajo el bloqueo de escritura. Un fallo de descifrado ya no se interpreta como texto plano. La recuperación de fotos de `JournalStore` conserva los archivos anteriores. `OfflineCacheProtectionTests` comprueba claves incorrectas, archivos dañados, almacenamiento inaccesible, lectura y escritura directa, copias por idioma, reinicio y huellas. Los datos regenerables admiten recarga. |
| L-70 y L-84 | `CatalogAccess`, bootstrap, Discover y el estado de sincronización comprueban titular, viaje y sesión. La denegación del catálogo sobrevive sin red hasta una renovación válida. El rechazo de gastos afecta al permiso del viaje, no borra el libro. `ContentAccessPolicy.ActiveAt` recompone los permisos al vencer una concesión. `CatalogAccessTests` adelanta el reloj y verifica mapa, detalle y Hoy, incluida la conservación de reservas propias. Los controles de reanudación, chat y exportación requieren confirmación en dispositivo. |
| L-71 | `ItineraryEditorContext.SubmitAsync` conserva para el alta una clave ligada al contenido en `DayPlannerStore` cifrado por titular y viaje. Confirmación de solapamiento y revisión no crean otra intención. Se recupera tras pérdida de respuesta solo al reintentar. `ItineraryCreationRetryTests` cubre cancelación, cambio de ámbito, edición distinta, falla al persistir y conflicto real. `ItineraryBuilderServiceTests` contrasta el reintento con la revisión nueva. No se generaliza la garantía a PATCH. |
| L-79 | `MobileBootstrapConcurrencyTests` retiene la publicación tras alta, reemplazo y revinculación. Comprueba limpieza, salida, cambio de ámbito y actualización posterior antes de liberar el delegado. Se conservó la protección vigente. |
| L-83 | `UserSessionService`, `FreeTrialAccessService`, `TodayRecommendationService`, `ItineraryService` y `TravelAssistantFeedbackService` revalidan el viaje seleccionado. `FreeBuilderTrialTests.MixedAccess` reproduce por HTTP el cruce al combinar pase y prueba, incluida otra prueba más nueva. Se ejercitaron Hoy, detalle, alta y valoraciones. |
| L-88 | Las tres pruebas de fallo de modelo, orquestación y PostgreSQL detectaron el problema antes de corregir. Se eliminó el texto SQL y la excepción completa de esos emisores. Los filtros de `Program.cs` evitan duplicados de categorías de EF y del manejador de errores. Se pierde detalle de esas categorías. El interceptor y el middleware conservan tipo de fallo, correlación y tiempos. `LogPrivacyTests` y `TravelChatServiceTests` comprueban marcas sintéticas incluso con excepción anidada, SQL lento y conversión fallida. No se verificaron proveedores de telemetría externos. |
| L-89 | Las cuatro combinaciones de cambio de viaje o titular durante el índice o la marca fallaban antes. `TripDocumentAttachmentService` descarta resultados tardíos y evita compensar en otro ámbito. Las escrituras del organizador y la eliminación quedan ligadas al contexto original. Se probaron cancelación, fallo de marca, fallo de compensación y reapertura desde el almacén. La selección de archivo se simuló. |
| L-91 | `ExpenseCsvExport` crea un archivo exclusivo por entrega. `ExpensesPanel` comprueba de nuevo el acceso antes de compartir. Se intenta borrar al cancelar, cerrar sesión, iniciar en frío o a los 15 minutos. Ese plazo se eligió para permitir lecturas diferidas. `ExpenseCsvExportTests` reproduce dos lectores, cambio de contexto y limpieza. El sistema puede suspender el temporizador o mantener un archivo abierto. Quedan por medir los permisos y la eliminación efectiva con receptor nativo. |

### L-64 · Contención local con autorización expresa

El usuario autorizó examinar indicios localmente y retirar del índice los cuatro planes, preservando copias, credenciales e historial. Se inspeccionaron en memoria los estados embebidos en los contenedores, sin extraerlos a disco, imprimir valores ni contactar proveedores. Tres planes tenían campos de credencial no vacíos y dos de esos tres también contenían cadenas de conexión con indicadores de credencial. No se certifica que el cuarto esté libre de secretos. No se evaluó vigencia ni se ejecutó Terraform.

Se ejecutó `git rm --cached --` con los cuatro nombres exactos documentados en la [segunda entrega](IMPLEMENTACION_02.md#L410). Los cuatro archivos siguen en su ubicación y conservan sus huellas iniciales. Se ampliaron `infra/terraform/.gitignore` y `.dockerignore`. El índice local y una reconstrucción del candidato en un clon local sin checkout mostraron cero planes, estados y variables reales seguidos en la ruta examinada. Se validaron 14 exclusiones y la conservación de dos ejemplos por índice. El clon local comparte objetos y no demuestra saneamiento del historial. HEAD conserva los cuatro planes hasta una futura integración.

**Sigue abierto para distribución e infraestructura.** El responsable autorizado debe verificar quién tuvo acceso, inventariar clones y copias, determinar vigencia, acreditar invalidación o descarte y resolver el tratamiento de la historia antes de exponerla. El ensayo local no requiere distribuir el repositorio ni acceder a esa infraestructura. No se tocó el historial, los remotos ni las credenciales.

### INT.2 · Entorno interno y prueba de arranque

La API activa el modo solo con `InternalTesting__Enabled=true` o `--InternalTesting:Enabled=true`. Limita la conexión principal a PostgreSQL local, sustituye el catálogo y las cotizaciones por proveedores de prueba y no registra la telemetría ni los procesos comerciales. Sin cotizaciones externas se conserva la conversión de identidad. Las escrituras de tienda, canje, verificación de correo y callbacks quedan cerradas. Las lecturas de oferta y estado siguen disponibles. En `FreeBuilderTrialTests.InternalTesting` se inyectó una configuración contradictoria y se verificó la configuración efectiva, incluidos correo, IA y Google. La compilación móvil con `-p:TravelCompanionInternalTesting=true` usa el identificador de aplicación `com.yuku.travelcompanion.review`, exige loopback, desactiva redirecciones automáticas del cliente de API y sustituye la tienda nativa. Estos ajustes son específicos del ensayo. Los valores predeterminados de la aplicación distribuible no habilitan ese modo.

En otro clúster PostgreSQL 17 nuevo, el binario de API de Release ejecutó `--check-launch` y `--migrate`. Se inició el servidor en loopback. Pasaron `/health/ready`, el inicio Free con instalación A, B y otra vez A, un acceso independiente con PIN, mapa con un marcador abierto y uno restringido, ciudad sin marcadores y rechazo 404 de restauración. Se detuvieron los procesos de prueba. [Resultado local](artifacts/impl06/candidate-5f87019f/smoke.log).

**Para repetir en esta máquina** se prepararon un [iniciador de prueba](artifacts/impl06/candidate-5f87019f/Start-InternalTest.ps1), binarios de la API local y un [APK interno](artifacts/impl06/candidate-5f87019f/review.apk). Son archivos ignorados. Desde la raíz, en PowerShell 7 para Windows, con .NET 10 y PostgreSQL 17 en PATH, se usó el siguiente control automático.

```powershell
pwsh -NoProfile -File artifacts/impl06/candidate-5f87019f/Start-InternalTest.ps1 -CheckOnly
```

Sin `-CheckOnly` el iniciador mantiene la API en `http://127.0.0.1:5289` hasta pulsar Entrar y muestra el PIN sintético de la sesión en esa terminal. Crea una base temporal nueva por ronda. No apunta a una base existente ni elimina directorios. Los datos del ensayo permanecen en la carpeta temporal que indica al terminar. Mantener el servidor durante los ensayos de reapertura. En un Android de revisión conectado por USB, el reenvío local es `adb reverse tcp:5289 tcp:5289`. Retirar solo ese reenvío al finalizar si se creó para la prueba. El primer ensayo del iniciador quedó esperando la salida de `pg_ctl`. Se detuvo esa instancia, se quitó la redirección que mantenía el proceso en espera y se repitió `-CheckOnly` con éxito. También se ensayó la ruta interactiva mediante una entrada de teclado simulada. Se confirmó arranque, generación de PIN y cierre sin guardar el PIN en este informe. El enlace USB queda pendiente. Huellas SHA-256 del iniciador `70FF28769C4562132DFEBDA72999DE1781BD605868EC6B36EBF838F70CE9F262` y de la API local `E2BE536169041875E688F97EBAED28A6987F548E8BC74311266B8328DDE13E7B`.

### INT.1 · Resultados del conjunto final

| Ejecución | Aprobadas | Fallidas | Omitidas |
|---|---:|---:|---:|
| Mobile.Tests | 975 | 0 | 0 |
| Shared.Tests | 110 | 0 | 0 |
| Api.Tests con PostgreSQL | 739 | 0 | 1 |
| **Regresión total** | **1.824** | **0** | **1** |

El caso omitido necesita una exportación privada de noviembre de Yuku. No se usaron datos personales. Frente a la cuarta entrega se sumaron 89 casos móviles, uno de Shared y 15 de API. Comparando método y multiplicidad de cada caso no faltó ninguno. Focos separados con 280/280 en móvil y 80/80 en API. En el recorrido normal de CI sin PostgreSQL, 680 de API aprobadas y 60 omitidas, sin fallos. La ejecución con el filtro `FullyQualifiedName~Postgres` enumeró 60 casos, con 60/60 tanto con `Pooling=false` como con `Pooling=true`. Uno de esos 60 también se ejecuta sin base. Ambos subconjuntos coinciden y ya están incluidos en el total. La ejecución fue en serie entre pasadas. No se reprodujo el timeout de L-82. No se ensayó la contención entre dos ejecuciones de limpieza.

**L-78.** `pwsh -NoProfile -File artifacts/impl06/recheck78.ps1 -Label snapshot` verificó 80 fuentes y repitió las seis pasadas. Las dos mediciones de inicio de resolución y entrada a métodos aprobaron 24/24 dos veces cada una. El registro original devolvió 20/24 y código 1 dos veces por las cuatro marcas conocidas descritas en la [tercera entrega](#correccion-l78). Se conservaron las aserciones y las 48 líneas normalizadas de cada traza no cambiaron. Se incluyó `CatalogAccess` y se simuló la limpieza de CSV en el arnés de salida. [Resumen de sondas](artifacts/impl06/snapshot-summary.log).

**Compilaciones Release con analizadores.** Shared, API y notificaciones sin errores ni avisos. Android con AOT y Windows compilaron tanto en el modo interno como en el modo normal con URL de prueba. Android tuvo 206 XC0025. Windows tuvo 206 XC0025, 36 MVVMTK0045 y 2 CS0169 en cada compilación. Se mantuvo la configuración de bindings. El APK interno tiene versión 1.0, código 155, para arm64-v8a y x86_64. `apksigner verify --verbose` devolvió 0 con firmas v1, v2 y v3 y 91 avisos de entradas META-INF. `aapt dump badging` confirmó el identificador de revisión. Los dos ensamblados internos declaran la URL de loopback. La restauración local de iOS y Mac Catalyst devolvió NU1101 por paquetes de referencia ausentes y runtime de iOS. Se requieren las herramientas de Apple en un Mac antes de incluir esas plataformas.

**Sin verificación nativa.** ADB no mostró dispositivos ni hubo AVD disponible. Se validaron XML y coincidencia de 1.092 claves en ES y EN. Pendientes el recorrido L-80, pantallas y controles de acceso en Release, denegación y reanudación, lector de CSV, selector de documentos y persistencia real. No se habilitó TalkBack, no se verificó lector de pantalla ni se modificaron ajustes de sistema. No se probaron tiendas, envío real, CI remota ni despliegue.

### Comandos y trazabilidad

Con SDK 10.0.401 y paquetes locales, se usaron estos comandos en las copias temporales. Las rutas de cada proyecto figuran en los comandos. El script de pruebas inició PostgreSQL temporal con SCRAM y puerto local separado. La cadena de pruebas se limitó al proceso. El apagado se comprobó al terminar.

```powershell
$out = Join-Path $PWD 'artifacts/impl06'
$local = @("-p:RestoreSources=$HOME/.nuget/packages", '-p:NuGetAudit=false')
$flags = @('--artifacts-path', "$out/cpu", '--verbosity', 'minimal', '-c', 'Release',
           '-p:RunAnalyzers=true', '-p:EnableNETAnalyzers=true') + $local
foreach ($project in 'TravelCompanion.Shared','TravelCompanion.Api','TravelCompanion.Notifications.Worker') {
    dotnet build "src/$project/$project.csproj" @flags
}
$A = 'tests/TravelCompanion.Api.Tests/TravelCompanion.Api.Tests.csproj'
$M = 'tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj'
$S = 'tests/TravelCompanion.Shared.Tests/TravelCompanion.Shared.Tests.csproj'
function Invoke-Check([string]$name,[string]$project,[string]$filter) {
    dotnet test $project @flags --filter $filter --logger "trx;LogFileName=$name.trx" --results-directory $out
}
Invoke-Check "focusW" $M "FullyQualifiedName~TripPreparationOrganizerTests|FullyQualifiedName~Expense|FullyQualifiedName~Free_preview_keeps|FullyQualifiedName~OfflineCacheProtectionTests|FullyQualifiedName~MobileBootstrapConcurrencyTests|FullyQualifiedName~ItineraryCreationRetryTests|FullyQualifiedName~ItineraryEditorContextTests|FullyQualifiedName~AnalyticsConsent|FullyQualifiedName~AccountViewModelContextTests|FullyQualifiedName~FreeMapViewModelTests|FullyQualifiedName~CatalogAccess|FullyQualifiedName~InternalReview|FullyQualifiedName~JournalStoreTests|FullyQualifiedName~SessionLogoutCoordinatorTests"
Invoke-Check "apiW" $A "FullyQualifiedName~FreeBuilderTrialTests|FullyQualifiedName~PinLoginEndpointTests|FullyQualifiedName~LogPrivacyTests|FullyQualifiedName~ItineraryBuilderServiceTests|FullyQualifiedName~FreeMapEndpointTests|FullyQualifiedName~CreatePlanAsync_falls_back_when_model_fails|FullyQualifiedName~AdminPinEndpointTests|FullyQualifiedName~PostgresAccountVerificationTests|FullyQualifiedName~InternalReview"
# Cada ejecución completa usó un TRX diferente y --results-directory $out.
dotnet test $M @flags
dotnet test $S @flags
dotnet test $A @flags
dotnet test $A @flags --no-build --no-restore --list-tests --filter 'FullyQualifiedName~Postgres'
# Repetido con Pooling=false y Pooling=true en la cadena del clúster temporal.
dotnet test $A @flags --filter 'FullyQualifiedName~Postgres'
# Sin la variable de conexión de prueba, sobre el mismo ensamblado.
dotnet test $A @flags --no-build --no-restore
$mobile = 'src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj'
$shared = 'src/TravelCompanion.Shared/TravelCompanion.Shared.csproj'
# Modo normal con URL local en otra salida, sustituyendo el indicador por -p:TravelCompanionApiBaseUrl=http://127.0.0.1:5289
foreach ($tfm in 'net10.0-android','net10.0-windows10.0.19041.0') {
    $platform = @('--artifacts-path', "$out/$tfm", '--verbosity', 'minimal', '-p:TravelCompanionInternalTesting=true') + $local
    dotnet restore $mobile "-p:TargetFramework=$tfm" @platform
    dotnet restore $shared @platform
    dotnet build $mobile -c Release -f $tfm --no-restore -p:RunAnalyzers=true -p:EnableNETAnalyzers=true @platform
}
```

### Conjunto que debe viajar a integración

La rama ya era `main`. No hubo commits, cambios de rama, despliegues ni operaciones con remotos. El índice solo cambió para retirar los cuatro planes autorizados. Se conservó la preparación anterior de `docs/plans/figma-premium-pilot.md`. Ese documento no es parte del candidato. **El índice por sí solo no contiene la entrega.** El conjunto usa el contenido del árbol de trabajo y 51 fuentes y recursos todavía sin seguimiento, 38 previos y 13 nuevos. No incluir archivos ajenos por arrastre.

- [Inventario exacto de entradas con SHA-256](artifacts/impl06/candidate-5f87019f/candidate.sha256) y [51 altas obligatorias](artifacts/impl06/candidate-5f87019f/required-files.txt). Se excluyeron los cuatro planes, `outputs`, los paquetes y libros de la raíz, los informes y los documentos de diseño ajenos. Se mantuvieron los cuatro PDF de demostración que forman parte de la API. Misma función de huella que en la segunda entrega.
- La copia `%TEMP%/tc06-final-ea188d8c` coincide con las 1.064 entradas del repositorio. SHA-256 `5F87019F0D6608DCCE637CDDA3335471D573BFE440E9A2F79C7BEE21A5AE7F01`. Las 379 entradas de MAUI y Shared coinciden entre esa copia, la de compilación interna `%TEMP%/tc06-mobile-1ddfa48b` y la raíz. SHA-256 `0B09AABF60D38D6840C25884BD1CB18FBFFE1EC45FDCBCE72FDEEA239F0805EC`. La API y las pruebas se congelaron después del móvil. Los cambios intermedios afectaron al perfil interno de API y su verificación.
- Las huellas de entrada de `PLAN_MEJORAS_02.md` y `IMPLEMENTACION_02.md` eran `27FCCBAC2DDA5AFBD09451B56823CC2B77A11BFCD7F4318B9C66783563471073` y `0E94D92C3EAA964C29D0DF88D648A2635503CE3C76F4384AFD4AA88CAC314475`. Se comprobó `git diff --check` y `git diff --cached --check`. Se cotejaron los manifiestos una vez terminadas las pruebas.
- [Huellas de resultados y binarios](artifacts/impl06/candidate-5f87019f/checksums.sha256), [API](artifacts/impl06/candidate-5f87019f/apiFinal.trx), [Mobile](artifacts/impl06/candidate-5f87019f/mobileFinal.trx), [Shared](artifacts/impl06/candidate-5f87019f/sharedFinal.trx), [PostgreSQL sin reutilización](artifacts/impl06/candidate-5f87019f/Poolfalse.trx) y [con reutilización](artifacts/impl06/candidate-5f87019f/Pooltrue.trx). La evidencia en `artifacts` es local. El manifiesto de resultados tiene SHA-256 `FEEF88EE4A11D1CA6831244E7E9225EA7D22CA49D87C175B693E520CA0476BDC`. Los alias `final` y `mobile` corresponden a las dos copias citadas. El APK interno verificado tiene SHA-256 `54206931C6B92CECB6DE552B2252F25C465E067BB843C5C12FBB83053452DECF`.

<details>
<summary>Archivos de código, pruebas y recursos sin seguimiento que requiere el conjunto</summary>

```text
src/TravelCompanion.Api/Services/InternalTestProviders.cs
src/TravelCompanion.Api/Services/RecommendationOpeningHours.cs
src/TravelCompanion.Mobile/Pages/CatalogAccessWatch.cs
src/TravelCompanion.Mobile/Platforms/Android/FreeMapPinIcons.cs
src/TravelCompanion.Mobile/Platforms/Apple/FreeMapPinIcons.cs
src/TravelCompanion.Mobile/Resources/Images/pin_free.svg
src/TravelCompanion.Mobile/Resources/Images/pin_free_selected.svg
src/TravelCompanion.Mobile/Resources/Images/pin_pass.svg
src/TravelCompanion.Mobile/Resources/Images/pin_pass_selected.svg
src/TravelCompanion.Mobile/Services/CatalogAccess.cs
src/TravelCompanion.Mobile/Services/ExpenseCsvExport.cs
src/TravelCompanion.Mobile/Services/FreeMapPinStyle.cs
src/TravelCompanion.Mobile/Services/InternalTestStore.cs
src/TravelCompanion.Mobile/Services/MobileBootstrapCopies.cs
src/TravelCompanion.Mobile/ViewModels/ScheduleViewModel.Offline.cs
src/TravelCompanion.Mobile/ViewModels/TravelChatViewModel.CardLocalization.cs
tests/TravelCompanion.Api.Tests/AdminPageFactory.cs
tests/TravelCompanion.Api.Tests/AdminPinEndpointTests.cs
tests/TravelCompanion.Api.Tests/CapturedLog.cs
tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.Account.cs
tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.InternalTesting.cs
tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.Isolation.cs
tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.MixedAccess.cs
tests/TravelCompanion.Api.Tests/LogPrivacyTests.cs
tests/TravelCompanion.Api.Tests/MobileSyncETagTests.cs
tests/TravelCompanion.Api.Tests/NotificationWorkerTests.cs
tests/TravelCompanion.Api.Tests/PlanningOpeningHoursTests.cs
tests/TravelCompanion.Api.Tests/PostgresAccountVerificationTests.cs
tests/TravelCompanion.Api.Tests/PostgresItineraryIdempotencyTests.Mobile.cs
tests/TravelCompanion.Api.Tests/PostgresPaginationTests.cs
tests/TravelCompanion.Api.Tests/PostgresPinGenerationTests.cs
tests/TravelCompanion.Api.Tests/PostgresPlacesDestinationTests.cs
tests/TravelCompanion.Api.Tests/PostgresReminderTitleTests.cs
tests/TravelCompanion.Mobile.LogoutHarness/LogoutDependencies.cs
tests/TravelCompanion.Mobile.LogoutHarness/TravelCompanion.Mobile.LogoutHarness.csproj
tests/TravelCompanion.Mobile.SyncHarness/SyncDependencies.cs
tests/TravelCompanion.Mobile.SyncHarness/TravelCompanion.Mobile.SyncHarness.csproj
tests/TravelCompanion.Mobile.Tests/AccountViewModelContextTests.cs
tests/TravelCompanion.Mobile.Tests/AnalyticsConsentRaceTests.cs
tests/TravelCompanion.Mobile.Tests/AnalyticsConsentTests.cs
tests/TravelCompanion.Mobile.Tests/CatalogAccessTests.cs
tests/TravelCompanion.Mobile.Tests/ExpenseCsvExportTests.cs
tests/TravelCompanion.Mobile.Tests/InternalReviewTests.cs
tests/TravelCompanion.Mobile.Tests/ItineraryCreationRetryTests.cs
tests/TravelCompanion.Mobile.Tests/MobileBootstrapConcurrencyTests.cs
tests/TravelCompanion.Mobile.Tests/MobileItinerarySyncTests.cs
tests/TravelCompanion.Mobile.Tests/MobileSyncFixture.cs
tests/TravelCompanion.Mobile.Tests/OfflineCacheProtectionTests.cs
tests/TravelCompanion.Mobile.Tests/ScheduleOfflineTestDependencies.cs
tests/TravelCompanion.Mobile.Tests/SessionLogoutCoordinatorTests.cs
tests/TravelCompanion.Mobile.Tests/TravelChatCardLocalizationTests.cs
```

</details>

## Sexta entrega · L-80 · Mapa Free en Android Release

**17 de diciembre de 2026 · Resultado global no aprobado.** Se comprobó la recuperación de MAP-01.d con dos instalaciones limpias. L-80 sigue abierto por el cierre de la app al cambiar de PIN y el recorte de texto. No se modificó la implementación. Esta ejecución actualiza el estado de L-80.a/b de la quinta entrega.

### Alcance y trazabilidad

- Se integró únicamente el candidato anterior en [`a78ef115b7c215907250531ac31bdc820f030d69`](https://github.com/JuanBZ92/TravelCompanion/commit/a78ef115b7c215907250531ac31bdc820f030d69). Se verificó `origin/main` en ese SHA y coincidieron las 1.064 entradas del manifiesto de fuentes `4FCB0705B0C7112D243DDBFD2BC5F37FF611C3CBA7C2DEB34CFAA04C6F2BB880`. El informe queda local sin otro commit. Las pruebas nativas usan loopback y son independientes del estado de Render.
- [APK interno](artifacts/impl06/candidate-5f87019f/review.apk) Release 1.0 (155), `com.yuku.travelcompanion.review`, SHA-256 `54206931C6B92CECB6DE552B2252F25C465E067BB843C5C12FBB83053452DECF`. Binario local `TravelCompanion.Api.dll` SHA-256 `E2BE536169041875E688F97EBAED28A6987F548E8BC74311266B8328DDE13E7B`. Se usaron los binarios verificados, sin recompilar el APK ni instrumentarlo.
- AVD temporal Pixel 6, Android 16 API 36 x86_64, 1080 × 2400 a 420 dpi, emulador 35.5.10. Sin cuentas personales. `adb -s emulator-5582 shell pm list packages com.yuku.travelcompanion.review` vacío antes de cada `adb -s emulator-5582 install -t <review.apk>`. Se desinstaló solo la app de revisión en el AVD entre rondas. [Instalaciones](artifacts/impl07/l80-qa/install.txt).
- API en `127.0.0.1:5289` con `InternalTesting`, PostgreSQL 17 temporal y datos sintéticos. Se inició con [direct.ps1](artifacts/impl07/l80-qa/direct.ps1), que invoca `Start-InternalTest.ps1`, mantiene abierta la sesión y permite cambiar los datos del clúster de esa ejecución. `/health/ready` devolvió `ready`. Conexión directa por `adb -s emulator-5582 reverse tcp:5289 tcp:5289`. Sin respuestas simuladas, ventas, envíos ni consultas a una API remota desde el APK. El mapa base de Google sí cargó por red.
- Con `mode.txt` en `empty` se deshabilitaron las tres ciudades sintéticas en `FreeMapCities`. Con `normal` se habilitaron. Para `hold` se retuvo esa tabla 11 segundos en una transacción temporal finalizada con rollback. El cliente pudo abandonar la espera mientras el servidor terminaba la solicitud. [Cambios de estado](artifacts/impl07/l80-qa/cities.log), [rutas, códigos y tiempos](artifacts/impl07/l80-qa/requests.txt) y [secuencia de capturas por proceso](artifacts/impl07/l80-qa/steps.log). Las evidencias son locales e ignoradas por Git.

### Verificación nativa por criterio

| Criterio y flujo | Resultado | Evidencia |
|---|---|---|
| L-80.a · Inicio sin registro | Aprobado | «Create my trip» y «Crear mi viaje» sin escribir PIN. Inicio, configuración y bootstrap con HTTP 200. Se canceló el formulario sin crear itinerario. [EN](artifacts/impl07/l80-qa/03-login.png) · [ES](artifacts/impl07/l80-qa/28-es-login.png) |
| L-80.a · Dos vacíos, botón real y reapertura | Aprobado | En ambas instalaciones, el primer GET de ciudades y el siguiente tras tocar «Retry» o «Reintentar» devolvieron 200 sin ciudades. El mensaje y el botón quedaron visibles, sin indicador permanente. Salir a Diario y volver produjo un tercer GET vacío. En EN también se probó Inicio de Android y reanudación. [Primero](artifacts/impl07/l80-qa/30-es-empty.png) · [segundo](artifacts/impl07/l80-qa/31-es-retry-empty.png) · [reapertura](artifacts/impl07/l80-qa/33-es-reopen.png) |
| L-80.a · Recuperación en caliente | Aprobado | Tras reactivar las ciudades, tocar el mismo botón obtuvo ciudades y Tokio con HTTP 200. Se retiró el error. Aparecieron las tres opciones y dos pines sin reiniciar el proceso, PID 4369 en EN y 8809 en ES. [EN](artifacts/impl07/l80-qa/13-tokyo.png) · [ES](artifacts/impl07/l80-qa/34-es-recovered.png) |
| L-80.a · Cancelación al salir durante una carga | Aprobado | Se eligió Kioto sin caché y se pasó a Diario mientras giraba el indicador. La respuesta 200 tardó 9,62 s en EN y 10,09 s en ES por la pausa inducida. Diario siguió activo. En ES, al volver apareció Kioto con un pin, sin error ni carga permanente. [Espera](artifacts/impl07/l80-qa/39-es-wait.png) · [Diario](artifacts/impl07/l80-qa/41-es-late.png) · [vuelta](artifacts/impl07/l80-qa/42-es-return.png) |
| L-80.a · Ciudad válida sin marcadores | Aprobado | Osaka devolvió 200, sin pines residuales ni error de ciudades. [«0 places»](artifacts/impl07/l80-qa/23-osaka.png) · [«0 lugares»](artifacts/impl07/l80-qa/43-es-osaka.png) |
| L-80.a · Cambiar PIN | **Falló** | Tres cierres fatales en tres intentos pese a los tres logout 204. Tras reabrir, quedó el acceso sin la sesión anterior. Se pudo ingresar con un PIN sintético independiente, HTTP 200, y apareció el [mapa normal](artifacts/impl07/l80-qa/27-pin.png). El cambio continuo de sesión queda bloqueado. |
| L-80.b · Escala y selección | Aprobado visualmente con observación | Tokio mostró dos pines diferenciados. Al seleccionar se amplió la zona y cambió el foco. Se probaron toque directo en ambos, anterior, siguiente, cierre y Atrás. El abierto mostró Demo A y el restringido ocultó nombre y detalle. La tarjeta restringida cubre parte del pin dorado en EN y lo tapa en ES ampliado. [Abierto](artifacts/impl07/l80-qa/14-open-pin.png) · [restringido](artifacts/impl07/l80-qa/15-next-locked.png) · [ES](artifacts/impl07/l80-qa/35-es-pin-locked.png). Radios solicitados de 4,5 km como mínimo y 1,2 km de foco en `FreeMapPage.xaml.cs:192–224`. No se midió el radio efectivo del SDK. |
| L-80.b · Ubicación denegada | Aprobado | [Ubicación precisa y aproximada sin conceder](artifacts/impl07/l80-qa/permissions-es-final.txt) durante el recorrido. Mapa y pines operativos sin diálogo de ubicación. No se simuló la pulsación de un permiso que la pantalla no solicita. |
| L-80.b · Idiomas y texto ampliado | **Falló parcialmente** | Los mensajes de vacío y el reintento fueron legibles en EN 1,0 y ES 1,5. La tarjeta restringida se pudo [desplazar](artifacts/impl07/l80-qa/36-es-scroll.png). En ES 1,5 se pierde la duración de la acción principal. Se comparó con ES 1,0. |

### Incidencias para corregir y volver a probar

1. **L-80.a · Bloqueo del cambio de sesión en Android.** Reproducción mínima en español con texto normal y las ciudades habilitadas desde el inicio. Pulsar «Crear mi viaje», cancelar las bases y tocar «Cambiar PIN» desde Tokio. El servidor responde 204 y la app se cierra. Android registra `APP CRASH(EXCEPTION)`, `System.InvalidOperationException`, `Content not found for active Microsoft.Maui.Controls.ShellSection`, ruta `IMPL_schedule`, en `ShellSectionRenderer.OnCreateView`. [EN 1,0](artifacts/impl07/l80-qa/crash-7777.txt) · [ES 1,5](artifacts/impl07/l80-qa/crash-8809.txt) · [ES 1,0](artifacts/impl07/l80-qa/crash-9329.txt) · [aviso de Android](artifacts/impl07/l80-qa/50-es-regular-change.png). El síntoma es reproducible sin la demora de red ni un cambio de ciudad. Revisar la secuencia de navegación y visibilidad de `ScheduleTab` en `src/TravelCompanion.Mobile/AppShell.xaml.cs:73–99,149–198` desde `ViewModels/FreeMapViewModel.cs:435–438`. La excepción confirma la sección afectada. La causa exacta de la transición sigue por aislar. Para aprobar, el login debe quedar visible en el mismo proceso, permitir otro PIN y no mostrar datos de la sesión anterior.
2. **L-80.b · Duración recortada con texto grande.** `src/TravelCompanion.Mobile/Pages/FreeMapPage.xaml:161–166`. El [árbol de interfaz](artifacts/impl07/l80-qa/34-es-strings.txt) contiene «Crear mi itinerario gratis · 30 min». La [captura al 150 %](artifacts/impl07/l80-qa/34-es-recovered.png) termina en «·». [Al 100 %](artifacts/impl07/l80-qa/49-es-regular.png) se ve completo. Repetir con ambas escalas y comprobar que la duración se lee y el control se puede pulsar.

**Interferencia del entorno.** En la primera ronda, después de la respuesta de Kioto y antes de volver desde Diario, Google Play Services [forzó un reinicio por actualización de módulo](artifacts/impl07/l80-qa/restart.txt) mediante SIGKILL. La reapertura recuperó el mapa. El ensayo de cancelación completo se repitió en ES sin interrupción. Este evento quedó fuera de los tres cierres por excepción de Shell.

### Regresión enfocada

`dotnet test` con configuración Release, paquetes locales y salida aislada. [Mobile.trx](artifacts/impl07/l80-qa/Mobile.trx) registró 62/62 y [Api.trx](artifacts/impl07/l80-qa/Api.trx) 4/4. Cero pruebas omitidas o fallidas. El renderizador nativo de Shell queda fuera de estas pruebas.

```powershell
$out = (Resolve-Path 'artifacts/impl07/l80-qa').Path
$flags = @('--artifacts-path', "$out/cpu", '--verbosity', 'minimal', '-c', 'Release',
           "-p:RestoreSources=$HOME/.nuget/packages", '-p:NuGetAudit=false', '--results-directory', $out)
dotnet test tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj @flags --filter 'FullyQualifiedName~FreeMapViewModelTests|FullyQualifiedName~FreeMapStoreTests|FullyQualifiedName~SessionLogoutCoordinatorTests|FullyQualifiedName~AuthSessionLogoutTests' --logger 'trx;LogFileName=Mobile.trx'
dotnet test tests/TravelCompanion.Api.Tests/TravelCompanion.Api.Tests.csproj @flags --filter 'FullyQualifiedName~FreeMapEndpointTests' --logger 'trx;LogFileName=Api.trx'
```

**Límites.** Solo se ensayó este AVD Android, sin dispositivo físico ni otras plataformas. Sin TalkBack, lector de pantalla ni biometría. Se aplicó el idioma al paquete de revisión y se amplió la fuente solo en el emulador descartable. Se cotejaron los [valores iniciales](artifacts/impl07/l80-qa/original.txt) y los [restaurados](artifacts/impl07/l80-qa/restored.txt). No se tocó el teléfono del usuario.

**Cierre local.** Se retiró el túnel ADB, se detuvieron la API y PostgreSQL, se verificó libre el puerto 5289 y se eliminó el AVD temporal con `avdmanager`. Se conservaron [70 evidencias locales con sus huellas](artifacts/impl07/l80-qa/manifest.sha256), incluidos los TRX y 50 capturas. SHA-256 del manifiesto `C8A80F75E869420163A5E23BDB0FB06A8B1CC1F2F37821AA01477C58460CACF3`.

**Estado del despliegue.** El push a `origin/main` incluyó `[skip render]` para impedir el despliegue automático previo a CI. GitHub devolvió cero ejecuciones de controles, cero estados publicados y ningún workflow de push para ese SHA. No se pudo verificar un build de Azure Pipelines con el artefacto `validated-release`. El estado agregado `pending` con cero entradas no demuestra que haya una ejecución en curso. Render seguía sirviendo `ae7f96e`, con HTTP 200 en `/health` y `/health/ready`. La actualización de la API queda pendiente de acreditar la CI del nuevo commit o de una autorización explícita para cambiar ese requisito. La validación Android se ejecutó en local durante esa espera.
