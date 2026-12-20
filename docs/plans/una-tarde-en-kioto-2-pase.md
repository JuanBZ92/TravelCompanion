# Una tarde en Kioto 2.0 · Pase Japón

Implementar las 16 vistas aprobadas en el cliente .NET MAUI. Una persona con pase puede armar y consultar un viaje, decidir qué ideas agregar, moverse entre ciudades y conservar sus recuerdos. El objetivo es trasladar el diseño a los flujos reales, con las capacidades que ya otorga cada cuenta.

## Cuándo empezar

1. **Primero Free.** Confirmar en el hilo principal que terminó su implementación y que no queda otro goal activo. Si sigue en ejecución, conservar este plan como siguiente tarea sin iniciar trabajo de pago ni interrumpir Free. No marcar completo un goal ajeno para abrir otro.
2. Al preparar el plan, el hilo principal informó terminado Free 2.0 en la beta 179. [Su registro](una-tarde-en-kioto-2-validacion.md) documenta las siete vistas vigentes en Android y la ejecución nativa de iOS pendiente. Esa limitación externa no impide comenzar el pase una vez cerrado Free. Si ya hay otra versión posterior, verificarla antes de avanzar.
3. En el arranque real, leer `AGENTS.md`, `src/TravelCompanion.Mobile/AGENTS.md` y [el procedimiento de cierre](../plan-completion.md). Registrar rama, HEAD, `git status --short`, ambos diffs, archivos nuevos y huella de las fuentes locales. La base observada al planificar fue `main` sobre `2d0ac8c4df33531e53d72be65dd4b6c4c177beb6`, con Free y otros cambios sin confirmar. **Conservar ese trabajo y el índice**, incluidas las correcciones de M11-00. No restaurar la base desde HEAD. Mantener separados los artefactos de la beta 179 y los del pase.

4. **Rama de diseño.** El hilo principal está separando el trabajo de Figma y Kioto de `main`. Esperar a que termine esa tarea. Este plan y el trabajo de Pase Japón pertenecen a la rama de diseño que contenga Free 2.0. Verificarla antes de editar. Si aún no está disponible, dejar el goal en espera sin decidir el corte de ramas ni mover cambios desde este plan.

## Diseño y límites

- Referencias de [preparación y mapa](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=71-2169), [durante el viaje](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=74-2642) y [componentes](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=69-2069). Usar las láminas 08–10 de la versión 2.0, en modo lectura. Los marcos de 412 × 892 orientan las proporciones. Ajustar texto, área segura, teclado y barras a cada dispositivo. Los datos del ejemplo y la cartografía ilustrativa se reemplazan por datos autorizados y el mapa nativo.
- En `Resources/Styles/Kyoto.xaml` ya existen Hoja `#FFFAF2`, tinta `#412E24`, sepia `#705B4B`, cedro `#8C6250`, marfil `#FFF9EF`, lino `#EFE1CF` y línea `#DECEB7`. Reutilizar esas claves y los controles de `EditorialUi`, con estilos de alcance explícito. En 2.0 el cedro identifica la acción principal, las secundarias usan texto o un borde fino y el lino señala una selección junto a otra señal visible. El paisaje se reserva para la bienvenida existente.
- Títulos serif, cuerpo Open Sans 16, apoyo 14 y paneles interiores con márgenes de 24 a 28 dp. Botones principales de unas 54 dp con altura adaptable. Todo control debe ofrecer al menos 48 × 48 dp, descripción localizada y foco coherente. Usar `AppResources.es.resx` y `AppResources.resx` con las convenciones existentes. Conservar voseo en español, formatos culturales, pluralización y zona horaria del viaje.
- Alcance móvil sobre las páginas y servicios actuales. Los 16 marcos representan estados, incluso secciones de una misma vista. No duplicar rutas, persistencia, fuentes de verdad ni servicios. Preservar el backend, los DTO, la versión de .NET y los permisos efectivos. Registrar cualquier límite de contrato sin inventar campos. Sin ventas, envíos reales, producción, cambios en Figma, commits, push ni deploy.
- Para cada fila registrar en `docs/plans/una-tarde-en-kioto-2-pase-validacion.md` el ID, la fuente final, la prueba o inspección y la evidencia por plataforma. **I** implementación, **A** automatización o revisión de fuente identificada, **N** comprobación nativa. P pendiente, OK verificado, F fallo, B bloqueo con motivo, NA sólo cuando no corresponde. Empezar con esta matriz y mantenerla sincronizada por ID. No convertir una prueba de lógica en una validación de pantalla.

## Orden del goal

Ejecutar P0 → P1 → P2 → P3 → P4 → P5 → P6 → P7. Validar cada lote al terminarlo. Las prioridades indican qué dependencias resolver antes. Las 16 vistas forman parte del objetivo.

### P0 · Base visual, navegación y aislamiento

| ID | Aceptación y flujo de producción | Prueba decisiva | I/A/N |
|---|---|---|---|
| P0.1 | Registrar la base posterior a Free, obtener un resultado inicial de las pruebas afectadas y revisar las diferencias locales en Shell, mapa, agenda, planificador, editor, diario y acceso. | Conservar manifiesto y resultados de partida. Separar fallos previos de regresiones. | P/P/NA |
| P0.2 | `AppShell.xaml(.cs)` conserva Viaje, Mapa, Asistente, Diario y Cuenta en pago. Aplicar Kyoto a las barras sin confundir la selección de contenido con el tema. En Free se conserva Pase Japón y su mapa. | Entrar por PIN, salir y cambiar Free → pago → Free. Revisar destino, iconos, traducción de Journal, pila y ausencia de vistas retenidas o superpuestas. | P/P/P |
| P0.3 | Revalidar `AuthSessionService`, usuario, viaje y permisos al abrir, reanudar y actuar. Cubrir constructor con pase, itinerario curado y sólo lectura. La apariencia no concede derechos de edición, búsqueda, documentos, asistencia, cálculo ni exportación. | Simular caducidad, revocación y cambio de viaje durante una petición. Descartar respuestas obsoletas, impedir escrituras indebidas y conservar la copia local permitida. | P/P/P |
| P0.4 | Aplicar los estilos anteriores también en vistas creadas en C#. Compartir sólo los elementos repetidos. Conservar las acciones de acceso, diagnóstico y escala de la beta. | Comparar botones, pestañas, hojas, tipografías y estados pulsado, inactivo, esperando y foco con el taller y con la versión Free final. | P/P/P |

### P1 · Crear el viaje y consultar la agenda

| ID | Aceptación y flujo de producción | Prueba decisiva | I/A/N |
|---|---|---|---|
| P1.1 | [01 Fechas y hoteles](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=71-2182). Extender la presentación de `BuilderSetupPage` y `BuilderSetupViewModel` a pago sin falsear `IsFree`. Mostrar fechas y alojamiento por tramo, permitir editar y quitar ciudades y crear el viaje una sola vez. | Probar alta, edición, cancelación, 1 → 2 → 1 ciudades, límites de días y tramos contiguos. Reabrir tras guardar y verificar ciudades, fechas y hoteles. | P/P/P |
| P1.2 | Conservar selección manual y sugerencias del catálogo en alojamiento y lugares. Usar Google sólo a través del backend cuando corresponda y lo permita la cuenta. | Demorar una búsqueda, cambiar ciudad y rechazar la respuesta anterior. Comprobar edición sin red y ausencia de consultas externas sin permiso. | P/P/P |
| P1.3 | [02 Itinerario](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=71-2240). En `SchedulePage` y `ScheduleViewModel`, mostrar Itinerario, Carpeta y Gastos, ciudad, semana seleccionable, hotel y momentos del día. Mantener hora de reserva fija, planes flexibles y acciones sobre cada bloque. | Recorrer 7, 14 y 21 días, avanzar entre semanas, cambiar de ciudad y volver desde un detalle. Debe conservarse la fecha. Cubrir día vacío, hotel ausente, cambio de mes y agenda curada. | P/P/P |
| P1.4 | El menú y la agenda siguen dando acceso a calendario, búsqueda, plan para ahora y acciones existentes según capacidades. La preparación pendiente se resuelve desde la ruta vigente. | Entrar sin viaje, con uno preparado y con sólo lectura. Verificar que Atrás, doble toque y reanudación no abren el formulario dos veces. | P/P/P |

### P2 · Personalización y propuestas

| ID | Aceptación y flujo de producción | Prueba decisiva | I/A/N |
|---|---|---|---|
| P2.1 | [03 Planificar los días](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=71-2377). Abrir el flujo real desde Viaje hacia `ImproveDayPage` y `DayPlannerViewModel`. Mostrar fecha de inicio, días aplicables, ritmo, preferencias y compromisos que se conservan. Respetar cuotas y límites reales. | Probar 1, 3, 5 y 7 días cuando quepan y una selección junto al fin del viaje. Cancelar o reintentar sin generar dos propuestas. | P/P/P |
| P2.2 | [04 Revisar la propuesta](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=71-2419). En `DayPlanProposalPage`, distinguir lo ya guardado de las ideas por fecha. Marcar y desmarcar, actualizar el total del botón y aplicar sólo la selección confirmada. Mantener separado el modo de reemplazo. | Verificar cero, una y varias ideas. Cancelar deja la agenda intacta. Al confirmar, volver al día correcto y comprobar que las reservas y los traslados permanecen. | P/P/P |
| P2.3 | Rechazar una propuesta obsoleta al modificar la agenda, cambiar de viaje o perder permisos. Ante confirmación incierta, reconciliar antes de repetir. | Simular respuesta perdida después del guardado y reintento. Comparar IDs y cantidad tras refrescar. Una operación confirmada produce un único cambio. | P/P/P |

### P3 · Descubrir y sumar una visita

| ID | Aceptación y flujo de producción | Prueba decisiva | I/A/N |
|---|---|---|---|
| P3.1 | [05 El mapa con pase](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=72-2342). `MapPage` y `MapViewModel` conservan mapa nativo, gestos, buscador, zoom y atribución. Ofrecer ciudades y filtros de categoría sobre datos autorizados, con selección reversible y estado sin resultados. | Cambiar rápidamente ciudad y búsqueda, probar paginación, posición de cámara y filtro activo al volver. No deducir la ciudad a partir de texto libre si existe un identificador de destino. | P/P/P |
| P3.2 | Resolver Favoritos con `FavoritesService`, `RecommendationDetailViewModel` y el catálogo permitido. Un `IsFavorite` nulo en la lista no implica “no guardado”. No consultar el detalle de cada pin. | Alternar favorito, volver al filtro y reanudar sin red. Confirmar que no se mezclan usuarios, que una baja de acceso excluye el lugar y que se distingue información parcial. | P/P/P |
| P3.3 | [06 La ficha de lugar](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=72-2485). La ficha inferior de 2.0 muestra flechas, calendario, ubicación, título, categoría, barrio, duración y texto disponible. Selección visible, desplazamiento y navegación limitados al conjunto mostrado. | Probar lista de uno, coincidencias geográficas, texto extenso, cierre, permiso revocado y mapa externo ausente. Conservar el acceso al detalle y sus favoritos. | P/P/P |
| P3.4 | [07 Sumar una visita](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=72-2628). El calendario abre `ItineraryItemEditorPage` desde `MapViewModel`. Precargar lugar e identificador, admitir fecha, momento, duración y nota. Mantener ruta pendiente cuando falte configurar el viaje. | Cancelar devuelve a la misma ficha. Guardar una vez y leer la visita en la agenda. Verificar alta manual, elección del catálogo y límite de edición. | P/P/P |
### P4 · Reservas, trayectos y traslados

| ID | Aceptación y flujo de producción | Prueba decisiva | I/A/N |
|---|---|---|---|
| P4.1 | [08 La reserva](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=72-2675). `ScheduleItemDetailPage` presenta hora local, indicaciones, dirección o mapa cuando existan, confirmación vinculada y acciones válidas hacia diario, gasto y ruta. Mantener edición, opciones y notas reales. | Abrir desde la agenda con y sin coordenadas, documento, conexión y permiso para consultarlo. Nunca exponer archivos de otro viaje. | P/P/P |
| P4.2 | [09 Llegar a tiempo](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=74-2655). `RoutePlannerPage` y `RoutePlannerViewModel` destacan salida estimada, origen, destino, modo y margen. Mostrar sólo resultados vigentes y permitir continuar en Maps. | Con dobles, una reserva a las 12:30, trayecto de 15 min y margen de 10 min da 12:05. Recalcular al cambiar origen o modo. Cubrir salida pasada, ubicación denegada, sin red y falta de permiso de cálculo. | P/P/P |
| P4.3 | [12 Tren a Osaka](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=74-2925). Reutilizar el editor de P3.4. `TripCityScope.TransferRoute` determina las dos ciudades de un traslado. Mostrar origen, destino, fecha y hora locales. Conservar recordatorios sólo si el evento es elegible. | Probar día de traslado válido e inválido, llegada anterior a salida, cambio de fecha, cancelación, edición y reapertura. No persistir una estación ficticia ni presentar dos campos de estación editables si sólo hay ciudades en el contrato. | P/P/P |

### P5 · Asistente, carpeta y gastos

| ID | Aceptación y flujo de producción | Prueba decisiva | I/A/N |
|---|---|---|---|
| P5.1 | [10 Asistente](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=74-2727). En `TravelChatPage` y `TravelChatViewModel`, diferenciar preguntar de armar planes. Conservar fecha, ciudad, historial, respuestas guiadas y apertura de ficha. El texto generado no modifica por sí solo el itinerario. | Con respuestas simuladas, preguntar por tiempo libre antes de una reserva, revisar la sugerencia y confirmar por P2.2 si corresponde. Probar error, reintento, cuota agotada, teclado y cambio de contexto. | P/P/P |
| P5.2 | [11 Carpeta del viaje](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=74-2796). `TripFolderPanel`, `TripPreparationViewModel` y `DocsPage` agrupan transporte, alojamiento, reservas y documentos. Conservar adjuntar, abrir y administrar según permisos. | Probar archivo ausente, cancelación, viaje curado con documentación y cuenta sin acceso a documentos curados. Distinguir adjuntos personales de los del catálogo. | P/P/P |
| P5.3 | En la carpeta indicar el alcance real de la copia descargada mediante `OfflineTripPreparationService`. Conservar preparación, estado parcial, progreso y reintento. | Descargar datos de prueba, cortar la red y verificar qué se puede abrir. Un fallo parcial no muestra “todo disponible”. Volver a conectar sin duplicar archivos. | P/P/P |
| P5.4 | [13 Gastos en yenes](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=77-2813). Integrar `ExpensesPanel`, `ExpenseBreakdownPage` y `ExpenseStore`. Conservar total, desglose por categoría y por día, importes pendientes, alta, edición, eliminación y exportación cuando proceda. | El ejemplo en JPY suma 36.000 + 12.600 + 4.300 + 2.500 = 55.400. Verificar ambos desgloses, total cero, moneda distinta y cambio ausente. Un importe sin cotización queda pendiente. | P/P/P |
| P5.5 | Una escritura de gasto se asocia a la actividad y viaje previstos. Proteger sincronización local, conflictos y permisos de desglose/exportación sin retirar el registro básico aplicable a Free. | Crear sin red, reintentar después de una respuesta perdida, cambiar de viaje con el editor abierto y cancelar exportación. Sin duplicados ni archivos compartidos automáticamente. | P/P/P |

### P6 · Recuerdos y cuenta

| ID | Aceptación y flujo de producción | Prueba decisiva | I/A/N |
|---|---|---|---|
| P6.1 | [14 Mi diario](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=77-2905). `JournalPage` presenta borradores separados de recuerdos confirmados, grupos por fecha, búsqueda y creación libre. Mantener entradas con y sin fotos y acceso a lectura, edición y álbum según plataforma. | Probar diario vacío, foto sin texto, texto sin foto y actividad eliminada. Revisar búsqueda y exportación permitida sin incluir borradores. | P/P/P |
| P6.2 | [15 Escribir un recuerdo](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=77-2981). `JournalMemoryPage` y `JournalStore` permiten continuar, guardar y descartar con confirmación. Mostrar qué queda en el dispositivo y qué se sincroniza. Conservar límites de texto y fotos. | Probar teclado, foto cancelada, segundo plano, borrador al reabrir, guardado sin conexión, conflicto remoto y reintento. Sin pérdida del escrito ni fotos ajenas. | P/P/P |
| P6.3 | [16 Cuenta y viajes](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=77-3026). `AccountPage` y `AccountViewModel` muestran cuenta, estado del correo, viaje activo, viajes disponibles, pase y preferencias. Mantener verificación, cambio y archivo de viaje, diagnóstico, salida y eliminación con los controles existentes. | Verificar cuenta sin viaje y con varios, recuperación, menú de privacidad y retorno a Viaje. Probar operaciones destructivas sólo mediante dobles o cancelación. Sin envíos reales. | P/P/P |
| P6.4 | Al salir o alternar perfiles, limpiar selección y datos del contexto anterior y conservar los borradores aislados correspondientes. Revalidar permisos antes de ejecutar acciones pendientes. | Probar PIN de pago A → B → Free, reanudación tras vencer el pase y respuestas tardías de mapa, agenda, asistente y diario. | P/P/P |

### P7 · Estados, regresión y entrega

| ID | Aceptación y flujo de producción | Prueba decisiva | I/A/N |
|---|---|---|---|
| P7.1 | Aplicar los estados del taller donde correspondan. [Carga](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=78-3004), [desconexión](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=78-3010), [agenda vacía](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=78-3016) y [sincronización pendiente](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=78-3025). | Forzar cada estado y su recuperación en la pantalla real. Mantener lo ya cargado y distinguir una respuesta vacía de un error. No ofrecer Cancelar si no puede detenerse o ignorarse la operación. | P/P/P |
| P7.2 | Comparar las 16 vistas con Figma, incluyendo navegación de ida y vuelta, estados de espera y textos largos. | Recorrido ES/EN al 100 %. Al 150 % revisar encabezados, calendario, editores, fichas, propuestas y acciones de las 16 vistas. Usar emulador aislado o ajuste de la app. Sin modificar el sistema del usuario ni activar TalkBack. | P/P/P |
| P7.3 | Volver a recorrer Free 2.0 sobre el nuevo candidato. Conservar las siete vistas, mapa inicialmente mixto, filtros reversibles, pines y grupos, ficha protegida, retorno tras cancelar y creación desde Viaje o calendario. | Revisar V2.01–V2.11 del registro de Free. Comprobar específicamente que Cuenta y el catálogo con permisos no aparecen en Free y que el pase no abre una compra real. | P/P/P |
| P7.4 | Estabilizar fuentes, repetir pruebas, compilar y revisar el diff completo frente a la base capturada en P0.1. | Adjuntar comandos, códigos de salida, totales, omisiones, avisos nuevos, huella de fuentes y SHA-256 del artefacto exacto. Repetir lo afectado por cambios posteriores. | P/P/NA |
| P7.5 | Comparar los resultados por vista y por plataforma. | Registrar captura saneada y diferencias de Android. Ejecutar iOS si hay Mac y entorno disponibles. Compilar de forma administrada en Windows no certifica iOS. | P/P/P |

## Verificación y cierre

Usar un viaje sintético del 7 al 13 de abril, con tramos de Kioto y Osaka. Validar que el día elegido para el traslado es admisible según los tramos. Usar viajes de 14 y 21 días para ejercitar cambio de semana, límites y retorno. Los importes, textos, estaciones, lugares y fechas de Figma son ejemplos de prueba. No incorporarlos como datos fijos del producto.

| Lotes | Pruebas existentes que conviene extender |
|---|---|
| P0–P1 | `AuthSessionAtomicTests`, `BuilderSetupViewModelTests`, `ScheduleDayNavigationTests`, `ScheduleTodayPresentationTests` |
| P2–P3 | `DayPlannerViewModelTests`, `DayPlannerComparisonTests`, `DayPlannerReplacementTests`, `CatalogAccessTests`, `MapUpdateBatchTests`, `ItineraryEditorContextTests`. Agregar casos del mapa de pago y favoritos si faltan. |
| P4–P5 | `ScheduleItemDetailTests`, `RoutePlannerViewModelTests`, `ItineraryEditorTimeTests`, `TravelChatMobilePresentationTests`, `TripPreparationRecoveryTests`, `ExpenseStoreTests`, `ExpenseCsvExportTests` |
| P6–P7 | `JournalStoreTests`, `JournalViewModelTests`, `AccountViewModelContextTests`, `FreeMapViewModelTests`, `FreeMapClusterTests`, `FreeMapStoreTests` y suite móvil completa |

Primero ejecutar las pruebas específicas con `--filter`. Luego, desde la raíz, usar como base los comandos siguientes y el perfil aislado que haya funcionado al cerrar Free. Usar una ruta de salida nueva por candidato. Las suites parciales no se suman al total.

```powershell
dotnet test tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj -c Release --verbosity minimal
dotnet build src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj -f net10.0-android -c Release --verbosity minimal --artifacts-path artifacts/kyoto-pase/candidato
git diff --check
```

Para ejecutar en Android generar una beta interna contra la API de prueba, con datos sintéticos y una versión disponible, siguiendo el registro Free. No usar endpoints productivos. Priorizar el emulador. No instalar en un teléfono personal sin autorización aplicable. La suite móvil enlaza fuentes seleccionadas y no prueba XAML ni mapas nativos. Evitar credenciales, correos reales, documentos personales y PIN en capturas o registros.

Antes de cerrar, revisar todos los IDs por separado. Corregir omisiones dentro del alcance y documentar desvíos de la maqueta motivados por permisos, plataforma, accesibilidad o datos. Informar como parcial toda validación nativa faltante, indicando el impedimento y cómo repetirla. Conservar las mejoras ajenas al alcance en una sección aparte. Entregar el registro de resultados y el estado de cada plataforma sin publicar cambios.
