# YUKU JAPAN · Rediseño de la app

Implementar la experiencia completa del [rediseño de YUKU JAPAN en Figma](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc/YUKU-JAPAN-%C2%B7-App-%C2%B7-Revamp?node-id=0-1) para quienes exploran gratis y quienes viajan con Pase. El objetivo incluye los cambios de navegación, interacción y backend necesarios. La estética de Kioto se conserva en su propia rama.

**Resultado esperado.** Un tester podrá explorar gratis sin registrarse, preparar un viaje, activar el Pase de prueba por PIN sin perderlo, consultar reservas sin conexión y encontrar recomendaciones en su recorrido. La primera instalación mostrará la propuesta de Figma con las seis funciones adicionales apagadas.

[Lotes y criterios de salida](#orden-de-implementación) · [Matriz de las 23 pantallas](./yuku-japan-revamp-cobertura.md) · [Validación y límites](#validación-y-cierre) · [Objetivo listo para ejecutar](#objetivo-para-iniciar-el-goal)

## Alcance

- Comparar `codex/kioto-figma-2` con `main` y distinguir cambios visuales, correcciones funcionales y mejoras de rendimiento.
- Integrar en `main` solo el backend que se pueda aislar fácilmente de la interfaz, junto con sus pruebas. Si exige trasladar cambios de la app o hay dependencias sin resolver, partir directamente de `main` y registrar qué se dejó en Kioto.
- Crear la rama del rediseño desde el `main` resultante al ejecutar el plan.
- Implementar las 23 pantallas de la primera entrega, ambos temas y los componentes compartidos. Aplicar las reglas de la presentación a los recorridos completos de Free y Pase Japón, con datos y acciones funcionales.
- Mostrar exclusivamente fotos propias de YUKU en las fichas de lugares. Usar el mapa cuando falte la foto o no se pueda cargar.
- Recomendar lugares junto al recorrido real por calles para quienes tengan Pase y conexión. En Free y sin conexión, usar la distancia a las paradas del itinerario.
- Calcular el tema automático por el amanecer y el atardecer de la ciudad del viaje, también sin conexión. Usar Tokio cuando falte el itinerario. Permitir fijar Día o Noche desde Cuenta.
- Simular la compra del Pase con un PIN de prueba emitido desde el administrador. Conservar el itinerario Free al canjearlo. Mantener desactivados los cobros reales.
- Conservar las funciones actuales sin pantalla equivalente en Figma y adaptar su estética. Controlar la visibilidad de las opcionales desde el administrador web del backend.

**Contexto de la beta.** La app aún no está en producción. No hay usuarios, versiones publicadas ni datos reales que migrar. Probar desde instalaciones limpias con datos sintéticos. Sí corresponde verificar que lo creado durante una prueba persista al reabrir la app y quede aislado entre sesiones y viajes.

## Base del rediseño

La comparación inicial de `main` (`00a5b8f`) y Kioto (`81ad26b`) identifica un candidato aislado en `PlacesController.Autocomplete` y `FreeBuilderTrialTests`. Cuando no hay coincidencias para una visita Free, la API evita consultar Google Places. La condición deja fuera las búsquedas de hoteles y las del Pase.

El cliente de `main` ya distingue `Hotel` y `Place` en `BuilderSetupViewModel` e `ItineraryItemEditorViewModel`. La inspección estática permite aislar [el controlador](../../src/TravelCompanion.Api/Controllers/PlacesController.cs) y [su prueba](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.cs). No hay cambios en Shared, el worker ni las migraciones. Los dos commits de Kioto mezclan otros cambios en un total de 194 archivos.

**Corte propuesto.** La revisión fue estática. Se contrastaron las ramas locales con `origin` y coincidieron. `main` es ancestro de los commits `e7c559d` y `81ad26b`. Ambos contienen trabajo visual. No fusionar Kioto ni aplicar esos commits enteros. Al empezar, actualizar las referencias y repetir la comparación si cambiaron.

| ID | Resultado exigido antes de avanzar |
|---|---|
| BASE-01 | Registrar SHA, estado del índice y archivos locales, incluidos adjuntos y documentos nuevos. Mantener intacta la rama de Kioto y el trabajo ajeno. Proponer un árbol de trabajo limpio y separado para el corte. |
| BASE-02 | Aplicar sobre el último `origin/main` solo el cambio de `PlacesController.Autocomplete` y su prueba en `FreeBuilderTrialTests`. Verificar que el diff se limite a esas dos rutas. Probar visitas Free con y sin coincidencias, hoteles Free y búsquedas con Pase. |
| BASE-03 | Si el corte es independiente y pasa las pruebas, llevarlo a `main` mediante una rama de integración y un PR acotado. Revisar la configuración efectiva de Render antes de publicar para evitar un despliegue no previsto. Verificar CI del PR y del SHA integrado. Si hace falta arrastrar código móvil, el cambio ya está en `main` o falla el aislamiento, dejar constancia y continuar desde `main` sin ese traslado. |
| BASE-04 | Crear `codex/yuku-japan-revamp` desde el SHA verificado de `origin/main` resultante. Comprobar el origen, incorporar los documentos del plan solo a la nueva rama y confirmar que no entró UI de Kioto. Si ya existe la rama al ejecutar, verificarla antes de reutilizarla sin sobrescribir trabajo. |

La [CI](../../.github/workflows/ci.yml) se ejecuta en PR hacia `main` y en su actualización. Un push aislado a la nueva rama de diseño no la dispara por sí solo. El [archivo de Render](../../render.yaml) declara el despliegue automático desactivado. Verificar el estado real del servicio al ejecutar. Si se bloquea una publicación, distinguirla de un fallo de aislamiento y dejar el corte pendiente sin forzar la integración. Avanzar con el trabajo independiente desde el último `main` válido.

**Correcciones móviles mezcladas con Kioto.** Usar como referencia las defensas de `AuthSessionService.TryApplySyncState` y `MobileSyncStateStore` frente a respuestas tardías, `BuilderSetupViewModel.VerifySaveAsync` si se pierde una confirmación, `FreeMapStore` ante 401/403 y `OfflineTripPreparationService` al descargar documentos repetidos. Verificar esos comportamientos en el rediseño y adaptar solo la lógica necesaria en su rama. El ajuste de la API por sí solo no filtra sugerencias locales antiguas del editor móvil.

## Orden de implementación

Ejecutar de R0 a R10. Cada lote incluye su integración real, pruebas focalizadas y revisión de las pantallas que toca. Los IDs de pantalla se desarrollan en la [matriz de cobertura](./yuku-japan-revamp-cobertura.md). Los demás criterios se definen en este documento. Todos están pendientes de ejecución.

| Lote | Entrega y comprobación para avanzar | Criterios |
|---|---|---|
| R0 · Base | Aislar el ajuste de API, decidir su integración con evidencia y verificar la procedencia de la rama nueva. | BASE-01 a BASE-04 |
| R1 · Sistema visual y navegación | Integrar recursos, tipografías, componentes, cuatro secciones y apariencia en una entrada real. Probar las dos vías de acceso. Verificar pronto la viabilidad del mapa de iOS, el entorno de canje y los recursos de diseño. | UI-01, UI-11, SIST-01 a SIST-04, TEMA-01 a TEMA-04 |
| R2 · Administrador y visibilidad | Persistir los seis controles, distribuir el estado y vincular cada acción existente. Verificar apagado, encendido, pérdida de acceso y reconexión. Repetir al cambiar sus puntos de entrada. | ADM-01 a ADM-04, EXTRA-01 a EXTRA-06 |
| R3 · Viaje y reservas | Con un viaje sintético ya creado, recorrer portada, agenda, mapa del día, reserva y documento sin conexión. Conservar el acceso al asistente. Completar las acciones cruzadas en R8 y R9. | UI-12 a UI-16 |
| R4 · Explorar | Abrir por ciudad, alternar mapa y lista, filtrar, guardar, abrir fichas con foto o mapa y verificar la protección de los bloqueados. | UI-02, UI-03, UI-04, UI-05, UI-06, UI-07 y FOTO-01 a FOTO-04 |
| R5 · Pase | Conectar beneficios, compra simulada, entrada con PIN y canje con conservación del viaje. Probar fallos de red, concurrencia y acceso inválido. | UI-08, PIN-01 a PIN-07 |
| R6 · Crear y planificar | Configurar llegada, noches, ciudades, hoteles y transportes. Crear propuestas y cambiar una sin perder las restantes. Verificar la vuelta desde Pase y desde una ficha sin viaje. | UI-09, UI-10 |
| R7 · Agregar y deshacer | Insertar desde Explorar en un hueco válido, cambiar fecha, guardar sin fecha y deshacer. Comprobar que mapa e itinerario coincidan aun con reintentos. | UI-06b, UI-13b, UI-14b, AGEN-01 a AGEN-04 |
| R8 · Recorrido real | Integrar el tramo activo, las sugerencias del catálogo y la hoja de filtros y asistente. Probar permisos y el comportamiento sin red. | UI-14c, RUTA-01 a RUTA-07 |
| R9 · Diario y Cuenta | Conectar fotos, notas, gastos y preferencias. Volver a probar las entradas desde la reserva, la activación del Pase y las funciones opcionales. | UI-17 a UI-19, revisión de UI-15 y EXTRA-01 a EXTRA-06 |
| R10 · Validación integral | Comparar el resultado completo con Figma, ejecutar regresión y recorrer viajes de 7, 14 y 21 días. Registrar evidencia por ID, plataforma y versión. | TEMA-05, QA-01 a QA-06 y revisión de todos los IDs |

R1 habilita los dos accesos para probar cada entrega en la app real. Mantener disponibles los destinos existentes hasta reemplazarlos. Si una interacción depende de un lote posterior, dejar abierta su comprobación de extremo a extremo y repetirla en ese lote. No darla por terminada con una maqueta.

## Funciones opcionales

La app ya usa [AppShell.ApplySessionTabs](../../src/TravelCompanion.Mobile/AppShell.xaml.cs) para decidir qué muestra según la sesión. [AuthSessionService](../../src/TravelCompanion.Mobile/Services/AuthSessionService.cs) representa los permisos. No se identificó un sistema general de interruptores de visibilidad en la revisión inicial de `main`.

**Decisión de producto.** Los seis interruptores comienzan apagados. Se gestionan desde el administrador web del backend y se aplican a todos los dispositivos del mismo entorno. Cada tester recibe los cambios sin instalar otra versión una vez que su app admite la función. Cuenta no tendrá un menú local para cambiar esos valores.

**Separación de ramas.** El panel, su almacenamiento, el contrato de sincronización y la interfaz móvil se desarrollarán juntos en la rama del rediseño. Son trabajo nuevo e independiente del ajuste de autocompletado que se evalúa para `main`.

**Entorno de administración.** El [perfil de API InternalBeta](../../src/TravelCompanion.Api/Services/RemoteBeta.cs) bloquea las páginas web de administración. Probar el panel en un entorno de desarrollo con administrador autenticado y base de prueba. Si se usa InternalBeta para los teléfonos, se necesita acceso administrativo privado al mismo conjunto de ajustes. Verificar el perfil efectivo antes de distribuir la beta. Mantener el bloqueo de acceso público al panel en InternalBeta.

### Propuesta de funcionamiento

1. **ADM-01 · Administración.** Añadir «Funciones de la app» al [administrador web](../../src/TravelCompanion.Api/Pages/Admin/Index.cshtml). Aplicar `AdminOnly`, proteger el formulario y validar las claves admitidas. Crear mediante EF una fila en PostgreSQL con todos los valores en falso y una revisión para detectar ediciones simultáneas. Preservar los controles existentes de analítica, Pase y personalización.
2. **ADM-02 · Contrato.** Incluir la visibilidad en [MobileSyncStateDto](../../src/TravelCompanion.Shared/Dtos/AuthDtos.cs), separada de los permisos. [GetSyncState](../../src/TravelCompanion.Api/Controllers/MobileController.cs) atiende sesiones Free y con PIN. Cambiar solo un interruptor debe actualizar el `ETag` sin forzar otra descarga del catálogo. Una respuesta 304 conserva la configuración vigente.
3. **ADM-03 · Actualización.** Aplicar los cambios al recibir una sincronización válida al iniciar, reactivar o recuperar la conexión. Solicitarla también tras entrar o cambiar de viaje. [MobileSyncStateStore](../../src/TravelCompanion.Mobile/Services/MobileSyncStateStore.cs) puede reutilizar la última consulta durante 15 minutos. Ese intervalo no garantiza una actualización periódica. Probar una actualización manual que omita esa espera.
4. **ADM-04 · Sin conexión.** Usar la última configuración válida para la sesión y el entorno. En una instalación sin configuración o ante una clave desconocida, mantener oculto el extra. Descartar respuestas tardías de otra sesión. Una revocación conocida prevalece sobre la caché.

**Prueba de aceptación propuesta.** Activar «Compartir itinerario» en el administrador. Comprobar que aparece tras actualizar en dos instalaciones habilitadas y que activar esa opción no activa iCalendar. Apagarla, comprobar el retorno sin red y la desaparición de sus accesos al reconectar. Probar también un usuario sin permiso, un intento de edición fuera de Admin y el reinicio del backend.

### Estado inicial acordado

| ID | Función | Inicio | Verificación al alternar |
|---|---|---|---|
| EXTRA-01 | Un plan para ahora | OFF | Cubrir Viaje, Asistente, la reapertura desde resultados previos y la entrada `FreeTimeDate`. Mantener la búsqueda normal y «Cerca de tu ruta». |
| EXTRA-02 | Importar y exportar iCalendar | OFF | Probar ambas acciones desde Viaje. Mantener el selector de fechas del itinerario. |
| EXTRA-03 | Compartir itinerario como texto | OFF | Poder ofrecerlo sin activar iCalendar. Comprobar que cancelar conserva el día. |
| EXTRA-04 | Mañana a un vistazo | OFF | Conservar el acceso al día siguiente mediante el selector aunque el resumen esté oculto. |
| EXTRA-05 | Exportar diario a PDF | OFF | Ofrecer la exportación únicamente en Android con entradas y permiso. Mantener la lectura de PDF de reservas. |
| EXTRA-06 | Exportar gastos a CSV | OFF | Mantener disponibles los gastos y sus totales. Si vuelve del Pase, comprobar otra vez el interruptor, la sesión y el viaje. Descartar la exportación pendiente si se desactivó. |

Una función visible debe respetar siempre los permisos de la sesión. Al ocultarla, retirar sus accesos de menús, atajos y rutas alternativas, evitar pantallas vacías y permitir volver a activarla. Mantener disponibles las acciones necesarias para completar los recorridos principales y salir de la sesión. La visibilidad no autoriza operaciones en la API.

**Funciones que permanecen disponibles según permiso.** La búsqueda del viaje se abre desde Viaje, Documentos y Diario. Mantener el control de recordatorios, la resolución de conflictos y el resto de funciones existentes con la nueva estética. La vuelta del Pase a Gastos debe apuntar a Diario. Activar cada extra de forma independiente para verificar su aspecto y volver a dejarlos apagados en el entorno de prueba.

## Referencias de diseño

Se revisaron las cuatro páginas del archivo. La [presentación](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=0-1) contiene cinco láminas. El [orden de entrega](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=62-483) y las [reglas de interacción](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=62-531) describen cambios de navegación y comportamiento además de la estética.

### Pantallas y recorridos

La [página de pantallas](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=2-2) contiene 23 marcos de 412 × 892 y dos entradas al prototipo, [Entrar gratis](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=3-1265) y [Cliente con viaje](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=3-2). Los números identifican los diseños. La [matriz de pantallas](./yuku-japan-revamp-cobertura.md) establece la comprobación de cada recorrido y enlaza las vistas diurnas y nocturnas.

| Grupo | Pantallas de referencia |
|---|---|
| Viaje | 12 Antes del viaje, 13 Itinerario, 14 Mapa del día, 15 Reserva y 16 Reservas |
| Explorar y Pase | 02 Explorar, 03 Kyoto mapa, 04 Lista, 05 Lugar con foto, 06 Lugar para comer, 07 Lugar con pase y 08 Pase Japón |
| Agregar al viaje | 06b Elegir el día, 13b Lugar agregado, 14b Mapa con agregado y 14c Cerca de tu ruta |
| Diario y Cuenta | 17 Fotos y notas, 18 Gastos y 19 Cuenta |
| Acceso y creación | 01 Bienvenida, 09 Crear viaje, 10 Armar un día y 11 PIN |

### Experiencia completa acordada

**Navegación.** Las cuatro secciones son Viaje, Explorar, Diario y Cuenta. Integrar asistente y reservas en Viaje, mapa y lista en Explorar, fotos, notas y gastos en Diario, y ajustes y acceso en Cuenta. Abrir sin conexión los documentos descargados para el viaje vigente.

**Agregar y deshacer.** En `main`, [MapViewModel.AddToItineraryAsync](../../src/TravelCompanion.Mobile/ViewModels/MapViewModel.cs) abre un editor si la persona tiene permiso y el viaje está preparado. En el nuevo recorrido se elige el día desde la ficha, se propone un hueco cercano y se agrega sin una confirmación adicional cuando no hay conflictos. Mostrar la misma numeración en el mapa y el itinerario. Ofrecer Deshacer y actualizar ambas vistas al revertir la visita.

Reutilizar la [creación y eliminación de visitas](../../src/TravelCompanion.Api/Services/TravelerItineraryService.cs) con identificación de reintentos y control de revisión. La ruta de deshacer propuestas de día está retirada.

| ID | Resultado que debe verificarse |
|---|---|
| AGEN-01 | Elegir un día permitido y sugerir una franja suficiente para la duración. Probar una reserva que empiece antes y termine dentro de la franja. Sin hueco, ofrecer otra fecha u hora o guardar sin fecha. Mantener la validación del servidor al confirmar. |
| AGEN-02 | Dos toques o el reintento tras perder la respuesta de creación usan la misma clave para la misma operación. Releer el día y verificar una sola visita persistida y una sola posición numerada. |
| AGEN-03 | Deshacer elimina solo la visita creada y actualiza el mapa y el itinerario. Ante respuesta perdida de la baja, consultar el estado antes de repetir. Si cambia la revisión, actualizar y proteger ediciones ajenas. |
| AGEN-04 | Cancelar, cerrar sesión, perder permiso o cambiar de viaje durante la operación no modifica el nuevo contexto. Verificar con dos sesiones distintas y una respuesta deliberadamente demorada. |

**Free y Pase.** Los resultados bloqueados de Free requieren contenido público seguro, sin nombres ni consejos privados. Los recuentos se obtienen del catálogo disponible. Una vez verificado el Pase, actualizar mapa, lista y ficha para el acceso vigente.

### Cobertura de los contratos de `main`

| Caso de Figma | Qué se puede aprovechar y qué queda por resolver |
|---|---|
| 05 Lugar con foto y 06 Lugar para comer | [RecommendationDto](../../src/TravelCompanion.Shared/Dtos/RecommendationDto.cs) no trae foto del lugar. Cuando falte, mostrar el mapa como indica Figma. Ver [origen de las fotos](#origen-de-las-fotos). |
| 04 y 07 Lugares con pase | [FreeMapPreviewService](../../src/TravelCompanion.Api/Services/FreeMapPreviewService.cs) entrega una clave opaca, coordenadas y estado para cada bloqueo. Si la lista necesita filtrar por categoría o zona, definir campos públicos limitados en el servidor. |
| 13 y 14 Itinerario y mapa | Compartir orden e identidad de cada actividad desde [TripScheduleDto](../../src/TravelCompanion.Shared/Dtos/TripScheduleDto.cs). Una parada sin coordenadas debe conservar su número en el itinerario. Evaluar disponibilidad por duración y reservas fijas. El servidor comprueba coincidencias de inicio, lo que no cubre todos los solapamientos. |
| 14 y 14c Cerca de tu ruta | [ItineraryRouteDto](../../src/TravelCompanion.Shared/Dtos/ItineraryRouteDto.cs) informa tiempos, sin geometría del recorrido. Ver [mapa del día y lugares cercanos](#mapa-del-día-y-lugares-cercanos). |
| 15 y 16 Reservas | [ReservationDocumentLinkStore](../../src/TravelCompanion.Mobile/Services/ReservationDocumentLinkStore.cs) vincula un documento local por reserva. [TripDocumentStore](../../src/TravelCompanion.Mobile/Services/TripDocumentStore.cs) gestiona los archivos por usuario y viaje. Verificar acceso y archivo antes de anunciar su disponibilidad sin red. |
| 17 y 18 Diario y Gastos | Reutilizar `JournalStore` y `ExpenseStore`. Free guarda localmente. Conservar las fotos locales cifradas y sincronizar solo los datos que permiten los contratos de la sesión. Comprobar el retorno a Gastos tras validar el Pase. |

**Pruebas que se pueden ampliar.** Para la agenda, partir de `AssistantFreeTimeWindowTests`, `ItineraryCreationRetryTests` y `PostgresItineraryIdempotencyTests`. Para los demás recorridos, revisar `FreeMapEndpointTests`, `TripDocumentStoreTests`, `JournalStoreTests` y `ExpenseStoreTests`. Añadir casos de numeración, respuesta perdida al deshacer, canje y retorno a Gastos. Son verificaciones previstas, aún sin ejecutar.

### Origen de las fotos

**Decisión de producto.** Las fichas [05](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=3-1688) y [06](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=3-1764) muestran una foto propia de YUKU del lugar seleccionado. En ausencia de foto se muestra el mapa. Quedan fuera las imágenes de Google Places, los bancos de imágenes y las portadas genéricas del destino.

**Propuesta de integración.** La [consulta actual de YUKU](../../src/TravelCompanion.Api/Services/SupabasePlaceSource.cs) no lee fotos. Comprobar si el [catálogo editorial](../yuku-catalog.md) tiene una referencia de foto por `place_id` que se pueda leer. Si falta, proponer una asociación en el [administrador de recomendaciones](../../src/TravelCompanion.Api/Pages/Admin/Recommendations.cshtml.cs) vinculada al [identificador estable del lugar](../../src/TravelCompanion.Api/Services/PlaceCatalog.cs), sin escribir en la base editorial externa. Usar una referencia opcional y versionada para reflejar altas, reemplazos y bajas sin publicar otra app. Reutilizar el [mapa nativo de la ficha](../../src/TravelCompanion.Mobile/Pages/RecommendationDetailPage.xaml.cs).

| Criterio | Comprobación prevista |
|---|---|
| FOTO-01 · Identidad | Mostrar la foto propia correspondiente al lugar. Verificar el recorte de Figma en día y noche. Cambiar de ficha durante la carga sin que aparezca la imagen anterior. |
| FOTO-02 · Alternativa | Con foto ausente, retirada o con error, mostrar el mapa y el marcador del lugar. Si el mapa tampoco carga, conservar ubicación textual, información y acciones disponibles sin red. |
| FOTO-03 · Acceso | Para una ficha bloqueada en Free, no enviar referencias privadas ni descargar imágenes. Evitar que la caché recupere contenido tras revocar el acceso o cambiar de sesión. |
| FOTO-04 · Carga | Verificar que abrir el mapa con muchos marcadores no dispara una descarga por marcador. Comprobar un cambio de imagen y una baja después de sincronizar. |

Si no hay una foto propia disponible para la validación, probar el contrato con datos sintéticos y dejar pendiente la comparación nativa con la foto editorial.

### Mapa del día y lugares cercanos

En [14 Mapa del día](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=23-345) la línea indica el camino a la próxima parada. [14c Cerca de tu ruta](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=23-570) reúne lugares, filtros y asistente en una hoja. «Cómo llegar» y «Volver al hotel» abren Google Maps.

**Límite actual.** [El servicio de rutas](../../src/TravelCompanion.Api/Services/GoogleRoutesService.cs) solicita tiempos y devuelve duración y hora de salida. [La API](../../src/TravelCompanion.Api/Controllers/ItineraryRoutesController.cs) exige permiso y un destino del viaje con horario definido. Free carece de ese permiso y los perfiles aislados desactivan el proveedor.

**Decisión de producto.** Con Pase vigente, permiso de rutas y conexión, buscar recomendaciones de YUKU próximas al trayecto real por calles hasta la siguiente parada. En Free o sin red, buscar alrededor de las paradas usando únicamente los lugares autorizados disponibles. Distinguir «Cerca de tu ruta» de «Cerca de esta parada». Mantener esta segunda opción si el cálculo falla, falta un extremo válido o el proveedor está desactivado.

**Caso de aceptación.** En un trayecto a pie de un templo a un museo, una cafetería está junto al camino pero lejos de los extremos. Debe aparecer con Pase si cumple los filtros. Otro café parece cercano en línea recta, pero el camino rodea un río y pasa lejos. No debe clasificarse como cercano al trayecto. Probar ambos casos con un trazado de prueba conocido.

**Propuesta de implementación.** Ampliar la consulta del tramo activo para solicitar [la línea del recorrido a Google Routes](https://developers.google.com/maps/documentation/routes/traffic_on_polylines) junto a los tiempos. Mantener la clave en el servidor. Calcular la proximidad de los lugares permitidos a los segmentos del trazado, deduplicar y excluir las visitas ya agregadas. Una distancia al recorrido no equivale a minutos adicionales de desvío. Evitar pedir una ruta por cada sugerencia o al mover el mapa. No guardar el trazado para uso sin conexión.

**Validación temprana por plataforma.** Android usa [Google Maps](../../src/TravelCompanion.Mobile/Platforms/Android/MapZoomControls.cs) e iOS usa [Apple MapKit](../../src/TravelCompanion.Mobile/Pages/MapPage.xaml.cs). Antes de dibujar rutas en iOS, verificar qué condiciones corresponden a la cuenta y al proyecto. Las [condiciones generales del servicio, sección 20](https://cloud.google.com/maps-platform/terms/maps-service-terms) restringen la combinación con mapas de otros proveedores. Las [reglas específicas para el Espacio Económico Europeo](https://developers.google.com/maps/comms/eea/routes) distinguen la geometría de las descripciones y los pasos. Verificar también [atribución y almacenamiento](https://developers.google.com/maps/documentation/routes/policies). Si el mapa actual es incompatible, evaluar un mapa de Google limitado a esta vista. Registrar como bloqueo cualquier credencial o configuración externa pendiente y dejar la validación del trazado abierta en esa plataforma.

| Criterio | Comprobación prevista |
|---|---|
| RUTA-01 · Pase | El trazado y las sugerencias usan el mismo origen, destino y modo. Verificar el caso del río y el café. Los filtros y el asistente respetan el mismo viaje y los permisos vigentes. |
| RUTA-02 · Free | Usar solo lugares desbloqueados y medir desde la parada elegida. No solicitar un recorrido al proveedor. Probar que la API deniega el cálculo sin permiso. |
| RUTA-03 · Sin conexión | Si faltan conectividad, cuota o respuesta del proveedor, recurrir a paradas y catálogo local autorizado. No mostrar un trazado anterior ni tiempos inventados. Si faltan lugares locales, informar y ofrecer reintentar. |
| RUTA-04 · Itinerario | Al cambiar de día, viaje, medio de transporte o próxima parada, descartar respuestas anteriores. Actualizar después de agregar o deshacer. Conservar numeración si faltan coordenadas. |
| RUTA-05 · Indicaciones | Verificar «Cómo llegar» y «Volver al hotel» con y sin GPS y el regreso a la pantalla de origen. Distinguir la ubicación de una parada de la posición del viajero. |
| RUTA-06 · Integración | Registrar solicitudes por tramo con un proveedor de prueba. Verificar aparte un recorrido real con proveedor habilitado y mapa compatible. Los perfiles aislados mantienen desactivada la integración externa. |
| RUTA-07 · Repeticiones | Numerar por actividad, incluso si dos visitas comparten el mismo lugar. Mantener el trazado del día separado de los marcadores de Explorar. Verificar el encuadre tras volver a la pantalla y retirar el trazado al perder acceso. |

Para actividades con hora se puede reutilizar [la próxima actividad con ubicación](../../src/TravelCompanion.Mobile/Services/AssistantFreeTimeWindow.cs). Para planes flexibles, partir del orden común del itinerario y contemplar un cálculo de geometría sin exigir una hora ficticia. Reutilizar [las indicaciones externas](../../src/TravelCompanion.Mobile/Services/RouteDirectionsUri.cs). Ampliar `GoogleRoutesServiceTests`, `ItineraryRouteEndpointTests`, `ItineraryRoutePolicyTests` y `RoutePlannerViewModelTests`. Añadir pruebas de ordenación específicas de 14c.

### Compra simulada mediante PIN

**Decisión de producto.** Desde [08 Pase Japón](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=3-1916), «Comprar» inicia la prueba con un PIN generado en el [administrador de accesos](../../src/TravelCompanion.Api/Pages/Admin/BuilderAccess.cshtml.cs). Identificar claramente la simulación sin cobro. Mantener «Ya compré» para entrar con un Pase existente. Solo el servidor confirma la activación.

| Criterio | Escenario y resultado esperado |
|---|---|
| PIN-01 · Con viaje Free | Canjear un PIN apto y sin viaje mediante [TravelPassController.Redeem](../../src/TravelCompanion.Api/Controllers/TravelPassController.cs). Conservar titular, identificador del viaje, fechas, hoteles y visitas. Verificar que siguen accesibles las notas y gastos creados en la prueba. Actualizar permisos, catálogo y pantallas de la sesión vigente. |
| PIN-02 · Sin viaje | Mostrar beneficios aunque todavía falte el identificador que exige [la oferta actual](../../src/TravelCompanion.Mobile/ViewModels/PaywallViewModel.cs). Si el PIN es nuevo y no tiene viaje asociado, se propone validar el acceso y abrir 09 Crear viaje. No crear un itinerario Free vacío para canjearlo. |
| PIN-03 · Ya compré | [El inicio de sesión](../../src/TravelCompanion.Mobile/ViewModels/LoginViewModel.cs) abre el viaje asociado o permite crearlo. Separar esta acción de la conversión del borrador y avisar si implica cambiar de cuenta. Un PIN ya asignado no puede adquirir un segundo viaje mediante canje. |
| PIN-04 · Error o cancelación | Un PIN incorrecto, vencido, revocado o asignado a otro viaje no convierte el borrador ni cambia al usuario de cuenta. Respetar límites de intentos. Permitir cancelar y volver a Free. Distinguir fallos de red de un código inválido. |
| PIN-05 · Interrupción | Suprimir el doble toque. Si se pierde la respuesta, comprobar la activación antes de repetir. El canje confirmado revoca la sesión Free anterior. Recuperar el acceso con el PIN solo tras confirmar que corresponde al mismo titular y viaje con Pase. Ignorar resultados tardíos de otra sesión. |
| PIN-06 · Aislamiento | Probar dos viajes que compiten por un PIN. Solo uno puede activarlo. Verificar que no se inicia facturación, no se envían correos reales y no se guardan códigos en registros ni capturas. |
| PIN-07 · Reutilización | Comprobar que eliminar el viaje de prueba no vuelve a habilitar el canje por otra persona. El titular conserva el inicio de sesión con su PIN mientras esté vigente. Usar códigos de simulación distintos de los accesos de pruebas de 7, 14 y 21 días. |

**Precaución en la recuperación.** [El inicio de sesión con PIN](../../src/TravelCompanion.Api/Controllers/AuthController.cs) marca el acceso como usado aun sin viaje. No ejecutarlo automáticamente para averiguar si se completó el canje. El servidor debe distinguir un código disponible de uno ya reclamado, incluso si se borró el viaje. [El cliente móvil](../../src/TravelCompanion.Mobile/Services/TravelCompanionApiClient.cs) debe distinguir una respuesta incierta, un límite de intentos y la simulación deshabilitada de un código incorrecto.

**Entorno de prueba propuesto.** La [app interna](../../src/TravelCompanion.Mobile/MauiProgram.cs) ya usa una tienda inactiva. Los [perfiles aislados de la API](../../src/TravelCompanion.Api/Program.cs) bloquean el canje junto con las compras. Validar primero con la API local de desarrollo, base de prueba y ventas y correo desactivados. Si la beta utiliza `InternalBeta`, prever una opción explícita de servidor limitada al canje de prueba, desactivada por defecto. Conservar el resto de los bloqueos, incluido el acceso público a la administración. Un interruptor visual nunca habilita una compra.

**Evidencia necesaria.** Ampliar `FreeBuilderTrialTests`, las pruebas de concurrencia de `FreeBuilderTrialTests.Launch` y `RemoteBetaTests`. Verificar el flujo en la interfaz con y sin viaje previo. Registrar por separado el perfil estándar bloqueado y el entorno que admita la simulación. Estos criterios aún están pendientes de ejecución.

### Día, noche y componentes

La [página de día y noche](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=2-3) compara 12 pares de pantallas, 02, 03, 06, 06b, 13, 14, 14c, 15, 16, 17, 18 y 19. Cuenta ofrece Día, Noche y Automática según la hora de Japón.

**Decisión de producto.** En Automática, la app usa el amanecer y el atardecer de la ciudad del viaje para la fecha actual en Japón. El cálculo es local, sin GPS ni consultas externas. Si todavía no hay viaje, se usa Tokio. En [19 Cuenta](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=3-1081) se puede fijar Día o Noche.

**Propuesta para resolver la ciudad.** Usar la fecha de hoy en `Asia/Tokyo` mediante [UpcomingActivitySelector](../../src/TravelCompanion.Shared/UpcomingActivitySelector.cs) y la misma ciudad base que Viaje. En un traslado con dos tramos que comparten fecha, [TripDayOverview.DayBases](../../src/TravelCompanion.Mobile/Services/TripDayOverview.cs) prioriza el tramo que empieza ese día. Usar el centro de la ciudad disponible localmente o las coordenadas del alojamiento de ese tramo. Si faltan datos válidos o la fecha queda fuera del viaje, recurrir a Tokio. Consultar otro día del itinerario o explorar otra ciudad no debe cambiar la apariencia de toda la app.

| Criterio | Comprobación prevista |
|---|---|
| TEMA-01 · Límites | Con un reloj de prueba, verificar la transición a Día al amanecer y a Noche al atardecer. Contrastar el cálculo con referencias independientes de dos ciudades y distintas estaciones. |
| TEMA-02 · Ciudad | Probar una jornada de traslado, un día sin actividades y la ausencia de viaje. Repetir con el teléfono en otra zona horaria, sin red ni permiso de ubicación. |
| TEMA-03 · Ciclo de vida | Actualizar al abrir, reanudar, cambiar de viaje, cruzar la medianoche japonesa o alcanzar la siguiente transición con la app abierta. Mantener la pantalla, la selección y cualquier edición en curso. |
| TEMA-04 · Elección manual | Día o Noche persiste al reabrir y prevalece sobre el cálculo. Al volver a Automática, aplicar el tema que corresponda en ese momento. |
| TEMA-05 · Validación visual | Comparar los 12 pares de referencia. Revisar las demás pantallas en ambos modos, también mapas nativos, controles creados en C#, barras, teclado y estados de carga y error. Registrar Android e iOS por separado. |

El modo claro está forzado en `App.xaml.cs`, `Platforms/Android/MainActivity.cs` y `Platforms/iOS/Info.plist`. Resolver los tres puntos dentro de la app sin modificar los ajustes del dispositivo.

El [sistema](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=6-2) define 24 variables de color, incluidas ocho de mapa. Componentes de referencia en [Navegación](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=4-130), [Botón](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=4-449) y [Fila de lugar](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=5-328).

| Uso | Día | Noche |
|---|---|---|
| Fondo | `#F1ECE3` | `#262422` |
| Tarjeta | `#FBF8F2` | `#33302D` |
| Texto principal | `#14130F` | `#F4EDE3` |
| Acento | `#8A6532` | `#CFB077` |
| Acción | `#1A1813` | `#CFB077` |

| ID | Resultado que debe verificarse |
|---|---|
| SIST-01 | Aplicar las 24 variables mediante recursos semánticos compartidos. Revisar los ocho colores de mapa y los colores fijos. Reutilizar [EditorialUi](../../src/TravelCompanion.Mobile/Pages/EditorialUi.cs) donde corresponda. Evitar valores distintos para la misma función en cada página. |
| SIST-02 | Confirmar recursos y licencias para Outfit ExtraLight en títulos 31/36 y cifras 66/72, Newsreader para lugares 30/35, listas 20/25 y cuerpo 17/25, Outfit en datos 13/18 y etiquetas 12/16 y Shippori Mincho para japonés. `main` solo incluye Open Sans en su carpeta de fuentes. Revisar la resolución tipográfica real en Release. |
| SIST-03 | Verificar íconos Lucide de trazo 1,5, márgenes de 24, espaciado de 4, 8, 12, 16 y 24, botones de 54 y radios de 20 a 24 en tarjetas y 26 en hojas. Preservar el aspecto de Figma con controles táctiles de al menos 48 dp y descripciones accesibles en español e inglés. |
| SIST-04 | Comprobar las cuatro secciones, sus estados activos, barra inferior, áreas seguras y orden de cierre de hojas. Probar Atrás, accesos directos, cambio de idioma y reanudación. Localizar los textos de los recorridos modificados y conservar funciones de `main` sin diseño propio, aplicando los seis interruptores. |

**Cobertura del relevamiento.** Se revisaron estructura, textos y rutas de los 23 diseños y nueve capturas representativas. El conector agotó su cuota al pedir las capturas adicionales de 19 y 13b. Falta comparar la implementación nativa con las referencias durante la ejecución.

## Validación y cierre

Al comenzar la ejecución, conservar una lista versionada de los IDs de este plan y su [matriz de pantallas](./yuku-japan-revamp-cobertura.md). Crear `docs/plans/yuku-japan-revamp-validacion.md` en la rama nueva, sin sobrescribir evidencia existente. Registrar por ID el punto de integración, la comprobación, el resultado y el enlace a la evidencia. Usar columnas separadas para implementación, pruebas automáticas, Android, iOS y servicios externos. Distinguir pendiente, aprobado, fallido, bloqueado y no aplicable con motivo.

| ID | Control de cierre | Evidencia esperada |
|---|---|---|
| QA-01 | Instalación limpia y acceso | Probar Free sin registro, PIN con y sin viaje, conversión con el mismo viaje, acceso de consulta, expiración y revocación. Probar dos viajes y que una respuesta o caché de uno no aparezca en el otro. |
| QA-02 | Viajes sintéticos | Con 7 días, crear, buscar hotel, agregar y deshacer. Con 14, probar traslado, mapa, hotel y PDF sin red. Con 21, probar cambios de día, reservas, diario, gastos y reanudación. Ejecutar con Pase y contrastar los límites Free sin ampliarlos. |
| QA-03 | Regresión de código | Ejecutar pruebas específicas tras cada lote y las suites completas de API, Shared y Mobile al estabilizar la rama. Incluir PostgreSQL aislado para concurrencia, migraciones y reintentos. Registrar fallos y omisiones, incluidos los tests que se saltan si falta la base de prueba. |
| QA-04 | Revisión visual y nativa | Compilar Android Release y probar en emulador. Compilar y probar iOS con Mac y simulador cuando estén disponibles. Verificar las 23 vistas y los 12 pares, texto largo y ampliado, teclado, recortes, botones y contraste. Mantener los ajustes del dispositivo, sin TalkBack ni pruebas al 150 %. Usar PIN. |
| QA-05 | Red, rendimiento y recuperación | Con el mismo viaje y dispositivo medir carga de mapa, paso a lista, cambio de día, llamadas de ruta e imágenes antes y después. Probar conexión lenta, corte y retorno. Registrar consultas, tiempos y errores observados. No aceptar descargas por marcador o cálculos de ruta por cada sugerencia. |
| QA-06 | Trazabilidad | Revalidar referencias, archivos, matriz y diff. Registrar SHA base, huella de las fuentes finales, comandos, resultados, plataforma, versión y hash del APK. Una modificación posterior exige repetir las verificaciones afectadas. Revisar que `main` solo recibió el corte autorizado, si correspondía, y que Kioto se conservó. |

### Comandos de referencia para la ejecución

Ejecutar desde la raíz de la rama correspondiente, con SDK y workloads compatibles. Preparar datos de prueba aislados y comprobar que las conexiones de pruebas no apunten a servicios reales. Usar la API de desarrollo local para la integración con el administrador. Los comandos siguientes son parte del plan y aún no se ejecutaron.

```powershell
dotnet test tests/TravelCompanion.Api.Tests/TravelCompanion.Api.Tests.csproj --filter "FullyQualifiedName~FreeBuilderTrialTests|FullyQualifiedName~BuilderSetupEndpointTests" --verbosity minimal
dotnet test tests/TravelCompanion.Shared.Tests/TravelCompanion.Shared.Tests.csproj --verbosity minimal
dotnet test tests/TravelCompanion.Api.Tests/TravelCompanion.Api.Tests.csproj --verbosity minimal
dotnet test tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj --verbosity minimal
dotnet build src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj -f net10.0-android -c Release -p:TravelCompanionInternalTesting=true --verbosity minimal
git diff --check
```

La compilación Android de prueba requiere acceso a la API local por loopback. Verificar el puerto antes de probar en el emulador. Para iOS usar el flujo de simulador de [CI](../../.github/workflows/ci.yml) con la arquitectura del Mac disponible y confirmar el destino de la API antes de iniciar la app. Seguir el [procedimiento de evidencia](../plan-completion.md). Mantener las comprobaciones nativas pendientes cuando falten recursos. La compilación de simulador no acredita una prueba en iPhone.

### Dependencias que pueden limitar la validación

| Dependencia | Cómo avanzar y qué dejar indicado |
|---|---|
| Figma, tipografías y fotos propias | Recuperar capturas faltantes al disponer de cuota y verificar las fuentes y los recursos autorizados. Usar datos sintéticos para probar estados. Si falta una imagen editorial, comprobar la alternativa con mapa y registrar la comparación pendiente. |
| Administración y PIN | Probar el panel privado y el canje en desarrollo. En `InternalBeta` comprobar los bloqueos predeterminados y, por separado, la opción de simulación con PIN sintético. No exponer la administración ni habilitar ventas. |
| Rutas y hoteles | El perfil aislado deshabilita Google Routes y Google Places. Usar respuestas de prueba para verificar los recorridos y registrar por separado la integración con proveedor habilitado cuando se disponga de un entorno autorizado y compatible. |
| Android e iOS | Documentar SDK, emulador, Mac, permisos y condiciones del mapa. Un bloqueo de plataforma no detiene los demás lotes ni acredita la paridad pendiente. |

## Objetivo para iniciar el goal

> Implementá R0 a R10 de `docs/plans/yuku-japan-revamp.md` en ese orden, con la matriz de `docs/plans/yuku-japan-revamp-cobertura.md`. Preservá Kioto y el trabajo local. Llevá a `main` solo el ajuste de autocompletado Free y su prueba si el corte es independiente y la verificación pasa. En caso contrario, partí directamente del último `main` válido. Creá `codex/yuku-japan-revamp` desde esa base y desarrollá allí la experiencia completa acordada para Free y Pase Japón. Dejá los seis extras apagados y controlables desde el administrador. Usá datos sintéticos, compra simulada con PIN y entornos de prueba. Sin cobros, envíos reales, cambios en Figma, despliegues ni publicación del rediseño. Registrá los resultados por ID y corregí las omisiones detectadas dentro del alcance. Antes de cerrar, revisá el plan completo contra la implementación final. Si algo sigue bloqueado, informá la causa, el criterio afectado y la comprobación restante sin darlo por aprobado.
