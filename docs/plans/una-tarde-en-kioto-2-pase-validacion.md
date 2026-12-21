# Una tarde en Kioto 2.0 · Validación de Pase Japón

Implementación local en `codex/kioto-figma-2` desde `e7c559d72e628c2dfd802bb2092ec70d29a8df76`. [Plan y criterios](una-tarde-en-kioto-2-pase.md). Esta base contiene Free 2.0 sobre el estado funcional del APK 169. Sin cambios locales al inicio. Evidencia local bajo `artifacts/kyoto-pase/`.

## Seguimiento por criterio

Cada fila separa implementación (I), prueba automatizada o inspección identificada (A), Android e iOS. P pendiente de ejercicio nativo específico, Parcial indica que se comprobó parte de los casos, OK verificado para el alcance indicado, F fallo, B bloqueo y NA sin aplicación. En P7.3 se verificó el recorrido de Free, con los límites de accesibilidad y de textos detallados en V2.09. Las pruebas de lógica no verifican pantallas. Los casos nativos pendientes se mantienen separados. Se excluyen el dispositivo personal, TalkBack y las pruebas al 150 % por indicación del usuario.

| ID | Flujo y fuente | Verificación | I | A | Android | iOS |
| --- | --- | --- | --- | --- | --- | --- |
| P0.1 | Base Free 179 en la rama de diseño. M11-00 ya está integrado. | Estado y manifiestos iniciales, pruebas focalizadas y revisión de Shell, mapas, agenda, planificador, edición, diario y sesión. | OK | OK | NA | NA |
| P0.2 | `AppShell.xaml(.cs)` separa la apariencia de la elección de contenido por sesión. | Inspección de rutas, titulares ES/EN, selección de contenidos y control de historial. Ver el recorrido de cambio de perfil más abajo. | OK | OK | OK | B |
| P0.3 | `AuthSessionService`, `MobileSyncStateStore` y el doble de sincronización. | `AuthSessionAtomicTests`, `CatalogAccessTests`, `TripDocumentStoreTests` y pruebas de agenda. Ver revocación y cambio de contexto debajo. | OK | OK | Parcial | B |
| P0.4 | `Kyoto.xaml`, `EditorialUi`, `kyoto_account.svg`. Estilos explícitos para vistas creadas en C#. | Inspección de estilos, foco, pulsación, estados deshabilitados y controles de beta. Compilación administrada Android. | OK | OK | Parcial | B |
| P1.1 | 01. `BuilderSetupPage`, `BuilderSetupViewModel` y resúmenes de tramos editables. | `BuilderSetupViewModelTests` cubre 1→2→1, 7/14/21, límites, reingreso, respuesta perdida y doble toque. | OK | OK | Parcial | B |
| P1.2 | 01. Editor de alojamiento y cancelación de búsquedas al guardar o cambiar de contexto. | `BuilderSetupViewModelTests` cubre respuestas viejas, edición manual y revocación. | OK | OK | Parcial | B |
| P1.3 | 02. `SchedulePage`, `ScheduleViewModel`, `ScheduleDayFilterViewModel`. Ciudad, mes, semana desplazable, hotel y momentos. | `ScheduleDayNavigationTests`, `ScheduleTodayPresentationTests` y `TripDayContextTests` cubren 7/14/21, cambio de mes y reserva fija. | OK | OK | Parcial | B |
| P1.4 | 02. `SchedulePage.HandleAppearingAsync`, `BuilderSetupNavigation`. Verificación de contexto antes del alta y retorno al mapa. | Inspección de menú, paneles, pestaña actual, identidad, vigencia y bloqueo de doble apertura. Los toques del hotel están separados de los días. | OK | OK | Parcial | B |
| P2.1 | 03. `ImproveDayPage`, `DayPlannerViewModel.SelectDurationAsync`. Fechas, 1/3/5/7 días, ritmo y preferencias. | `DayPlannerViewModelTests` cubre fin de viaje, opción obsoleta y mismo identificador al reintentar. | OK | OK | Parcial | B |
| P2.2 | 04. `DayPlanProposalPage` y `PlannerDayGroup`. Compromisos por día separados de propuestas seleccionables. | Cero, una y varias ideas, reserva fija y traslado, totales, deselectar y aplicación parcial. Se mantienen los comandos de reemplazo y comparación. | OK | OK | Parcial | B |
| P2.3 | `DayPlannerViewModel.ApplyAsync`, guardado de borrador, lectura de revisión y comprobación del recibo en `DayPlanService`. | Prueba con doble de recibo y recarga tras respuesta perdida. Mismos IDs de operación y selección, sin duplicados. Se rechazan borradores obsoletos. | OK | OK | P | B |
| P3.1 | 05. `MapPage` y `MapViewModel`. Mapa nativo, búsqueda, ciudad, categorías y lista paginada. | `PaidMapViewModelTests`, `PlaceAutocompleteTests` y revisión del redibujo al cambiar de ciudad. | OK | OK | Parcial | B |
| P3.2 | 05. `FavoritesService.KnownIds`, filtro acotado al catálogo permitido y al usuario. | Favoritos conocidos localmente, regreso de detalle, revocaciones, sin red y respuestas tardías en `PaidMapViewModelTests`. | OK | OK | P | B |
| P3.3 | 06. `MapPage`, `MapViewModel`, `MapPinSelectionStyling`. Flechas, calendario, ubicación, selección y detalle. | Conjunto único para pines y fichas, ubicaciones coincidentes, cruce de página y errores de detalle. | OK | OK | Parcial | B |
| P3.4 | 07. `ItineraryItemEditorPage`, `ItineraryItemEditorViewModel` y lanzamiento desde mapa. | `ItineraryEditorVisitTests`, guardado y vuelta a la fecha elegida, cancelación, edición, catálogo y cambio de contexto. | OK | OK | Parcial | B |
| P4.1 | 08. `ScheduleItemDetailPage` y `ScheduleItemDetailViewModel`. Mapa, edición autorizada, documento, ruta, diario y gasto. | `ScheduleItemDetailTests` y `TripDocumentStoreTests` verifican permisos para títulos y archivos, vigencia de la selección y aislamiento entre viajes. | OK | OK | Parcial | B |
| P4.2 | 09. `RoutePlannerPage` y `RoutePlannerViewModel`. Salida local, modo, margen y apertura de Maps. | `RoutePlannerViewModelTests` comprueba con dobles 12:30 menos 15 y 10 minutos, salida pasada, ubicación, denegación y cambios durante el cálculo. | OK | OK | Parcial | B |
| P4.3 | 12. `ItineraryItemEditorPage`, `ItineraryItemEditorViewModel`, `TripCityScope.TransferRoute`. Origen y destino según el tramo autorizado. | `ItineraryEditorTimeTests` y pruebas del editor para tramos contiguos, llegada anterior, hora, cancelación, edición, reingreso y avisos elegibles. | OK | OK | Parcial | B |
| P5.1 | 10. `TravelChatPage` y `TravelChatViewModel`. Preguntas, completar día y búsqueda como acciones diferenciadas. Fecha y ciudad por tramo. | 120/120 en el filtro de chat, asistente y sesión. Se comprueba el destino tras el traslado, una respuesta guiada, permisos y cambio de viaje con dobles. La suite no monta todo el chat MAUI. | OK | OK | Parcial | B |
| P5.2 | 11. `TripFolderPanel`, `TripPreparationViewModel`, `DocsPage` y `DocsViewModel`. Documentación personal y curada con permisos separados. | Pruebas de archivo local, documento ausente, cancelación, permiso retirado y cambio de usuario. | OK | OK | Parcial | B |
| P5.3 | `OfflineTripPreparationService`. Progreso, archivos pendientes, resultados parciales por documento y reintento. | 124/124 de carpeta y documentos. PDF sintético, documento inválido repetido, red interrumpida, reapertura sin red y reintento con dobles. | OK | OK | P | B |
| P5.4 | 13. `ExpensesPanel`, `ExpenseBreakdownPage`, `ExpenseStore`. Alta, edición, baja, totales y vistas por día o categoría. | `ExpenseStoreTests` y presentación. 36.000 + 12.600 + 4.300 + 2.500 = 55.400 JPY, total cero y partidas sin cotización. | OK | OK | Parcial | B |
| P5.5 | `ExpensesPanel`, `ExpenseStore`. Viaje y actividad de origen, vigencia de la exportación, sincronización y registro local básico. | 35/35 del filtro Expense. Conflicto, permiso, cancelación, acuse ajeno y mismo identificador al reintentar una respuesta perdida. | OK | OK | P | B |
| P6.1 | 14. `JournalPage` y `JournalViewModel`. Borrador separado, fecha, búsqueda, entradas con o sin foto y álbum según plataforma. | `p6journal/journal.trx`. Diario vacío, actividad ausente, grupos por fecha, creación y exclusión de borradores de búsqueda y álbum. | OK | OK | Parcial | B |
| P6.2 | 15. `JournalMemoryPage`, `JournalText` y `JournalStore`. Cierre, continuación, descarte confirmado, guardado y sincronización pendiente. | Límites de título, lugar, cuerpo y fotos, texto sin foto y foto sin texto, estado local, conflictos, reintento y separación por perfil. `78:3025` requiere guardado local confirmado. | OK | OK | Parcial | B |
| P6.3 | 16. `AccountPage`, `AccountViewModel`. Viaje activo, pase, viajes, acceso, recuperación, diagnóstico, preferencias y salida. | `AccountViewModelContextTests` comprueba varios viajes, ausencia de viajes frente a error, cambio de cuenta, cancelación tardía de borrado y retorno sin pedir otro token. | OK | OK | Parcial | B |
| P6.4 | `MapViewModel`, `ScheduleViewModel` y su parcial Offline, `TravelChatViewModel`, `JournalViewModel`, `AccountViewModel`. Versionado de contexto y permisos antes y después de esperar. | 216/216 en `p6scope/p6.trx`. A → B → Free, selección previa, revocación de búsqueda, 401 tardío y recarga de agenda. Los diálogos se inspeccionan por fuente. | OK | OK | Parcial | B |
| P7.1 | `ImproveDayPage`, `DayPlanProposalPage`, `DayPlannerViewModel`, `MapPage`, `SchedulePage`, `JournalMemoryPage`. Espera, desconexión, tarde sin actividades y recuerdo pendiente. | `p7-states2.trx`, 472/472. Generación tardía ignorada al cancelar, búsquedas sin conexión frente a cero resultados, tarde libre y guardado pendiente. | OK | OK | Parcial | B |
| P7.2 | Nueva consulta de los 23 marcos. `KyotoMasthead` en `EditorialUi.cs`, SVG del nodo `87:2959`, hoja de PIN y acciones de cierre alineadas al título. | Figma confirmó una marca por marco y 日本 visible solo en `42:2001`. Revisión de XAML y C#, contenido localizado y adaptación al área segura. | OK | OK | Parcial | B |
| P7.3 | Flujos Free sobre Shell, bienvenida, PIN, mapa, selector, ficha, Pase y alta compartida. | Revisión por V2.01–V2.11 y pruebas del mapa y de acceso. Ver el registro de regresión. | OK | OK | OK | B |
| P7.4 | Validación de los proyectos afectados, fuentes, diferencias y artefacto. | Registro de cierre al pie. | OK | OK | NA | NA |
| P7.5 | Comparar los resultados por vista y por plataforma. | Registrar captura saneada y diferencias de Android. Ejecutar iOS si hay Mac y entorno disponibles. Compilar de forma administrada en Windows no certifica iOS. | OK | OK | OK | B |

## P0 · Base y acceso

`initial/` conserva rama, índice y diferencias vacías. La huella SHA-256 de `sources.sha256` es `F50A779B92FCBA334E26B056874C317F72BBA8F597A58A90ABAF8390B59CCC4F`. Pasaron 571/571 pruebas iniciales en `p0-before.trx`. La compilación Release de referencia del mismo árbol dio 244 avisos XC0025 y cero errores. Las 1244 pruebas de esa referencia corresponden al estado previo al Pase.

El tema de las pestañas es compartido. La sesión sigue determinando qué mapa y qué contenido de acceso se montan. Se comprueba la vigencia antes de habilitar Google, rutas o documentos y la versión de sesión dentro del bloqueo que aplica la sincronización. Una baja ya conocida prevalece sobre las banderas almacenadas. La actualización remota sigue sujeta a la disponibilidad de red. Pasaron 313/313 pruebas focalizadas, incluidas seis nuevas (`p0auth/auth.trx`). `p0-compile.log` registra el destino Compile de Android, sin errores.

## P1 · Alta y agenda

En la primera ejecución falló una expectativa del formulario de pago desplegado. La prueba ahora comprueba que la dirección o el hotel cargados siguen visibles y que se puede abrir la edición completa. Se conserva la expansión de Free. Pasaron 81/81 del formulario y 88/88 de navegación y presentación. La repetición conjunta dio 250/250 en `p1-final.trx` y `p1-final-compile.log` registra Compile sin errores. La tira horizontal mantiene objetivos de al menos 48 dp y permite desplazar la semana cuando no entra.

## P2 · Planificador y propuesta

En `p2logic/before.trx` se reprodujeron dos fallos de duración. Repetir una opción ya seleccionada reiniciaba el identificador de generación y una opción antigua podía cambiar el rango. Tras la corrección pasaron 126/126 (`p2logic/p2.trx`) y 136/136 en el filtro conjunto (`p2.trx`). La compilación administrada de Android pasó. `DayPlanStopDto` no ofrece una duración de visita separada. Se muestra el momento y el contenido disponible, sin interpretar los minutos de caminata como duración de la visita.

## P3 · Exploración y visita

La lista no incluye un ID de ciudad independiente. Se restringe el catálogo al destino y a los permisos. Solo se usa la parte de ciudad del formato estructurado de YUKU cuando existe. Los lugares sin ciudad identificada siguen disponibles en Todas las ciudades. El detalle individual confirma el favorito sin consultar cada pin. El menú informa que la lista local puede ser parcial.

Durante el desarrollo faltaron métodos en los dobles y falló el caso de catálogo ilegible. Se restituyó el contrato del doble y se muestra el error cuando falta el catálogo. Pasaron 123/123 pruebas de mapa (`p3map/p3-focus2.trx`), 62/62 del editor y 186/186 del filtro conjunto (`p3-current3.trx`), con Compile correcto. La 180 es solo un candidato intermedio para preparar el recorrido local.

## P4 · Reserva, ruta y traslado

Una prueba detectó que el texto abreviado de ruta perdía la advertencia sobre estimaciones. Se restituyó y pasaron 17/17 de ruta, 54/54 de detalle, 65/65 del editor y 148/148 del filtro conjunto (`p4.trx`). Compilación administrada Android correcta. El transporte se identifica por el título y las ciudades del traslado. El contrato carece de campos independientes para el vehículo y las estaciones. Se conserva el único lugar de origen opcional. En la prueba local sin proveedor, los resultados de cálculo se comprueban con dobles.

## Preparación del emulador

La primera prueba del APK de revisión 180 con el emulador aislado en C: permitió abrir y cancelar el alta desde la pestaña y la ficha, cambiar de ciudad y recorrer los pines con un PIN sintético. Se detectaron una etiqueta accesible incompleta sin ciudad y el marcador genérico de Free en el mapa de pago. La comprobación de sus correcciones corresponde al candidato posterior. Por preferencia del usuario, probar G: para el próximo emulador nuevo. Conservar el SDK en su ubicación actual.

## P5 · Asistente, carpeta y gastos

Resultados focalizados en `p5expense/expense.trx` y `p5folder/p5.trx`. La revisión cruzada corrigió una ciudad equivocada en días sin actividades posteriores a un traslado, y la exposición de texto editorial en una reserva tras un rechazo. `CatalogAccessTests` contrasta 401, 403, 404 y fallo transitorio con notas personales. Solo se conserva la copia editorial ante un fallo transitorio con permiso vigente. El asistente pasó `p5chat/focus3.trx`. Las pruebas de agrupación no certifican los selectores nativos, el envío a un proveedor ni la apertura de un PDF en otra app.

## P6 · Diario, cuenta y perfil

Pasaron 107/107 del filtro Journal y TripSearch. Las pruebas de cuenta y el filtro conjunto de P5 y P6 corrieron en Release. La compilación intermedia encontró una referencia incompleta del regreso al diario, resuelta al integrar el controlador. `p6-second.trx` dio 681/681 y `p6-second-compile.log` registra Compile Android correcto. Los filtros se superponen y no se suman.

## P7 · Estados y revisión de Figma

Inicialmente se restringió de más la cancelación, lo que dejó esperando la prueba de reemplazo y falló el guardado. Se detuvo sólo esa ejecución. Se mantuvo la cancelación durante la solicitud y se oculta al recibir la confirmación que hay que conciliar. Los reintentos conservan su operación. La generación descarta una respuesta que llega tras cancelar.

La 181 fue una verificación intermedia, anterior al ajuste de Figma. Al volver a leer [Free](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=42-1992), [Una semana en Japón](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=71-2169) y [Durante el viaje](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=74-2642) se verificaron los siete marcos Free y los dieciséis del Pase. Todos usan la marca de 146 × 37, con línea de cobre de 56 × 1. Se reutiliza como un único vector con el texto Bodoni delineado. El resto de los títulos es texto nativo. La referencia de alineación es 26 dp a la izquierda y 14 dp bajo el área segura, salvo la bienvenida, que deja 27 dp. Las láminas miden 412 × 892. Se conserva el acceso a diagnóstico y a opciones reales aunque no figuren en el ejemplo. No se modificó Figma.

## Comprobaciones intermedias de la 183

La revisión de las capturas del 182 motivó un segundo ajuste. En la propuesta de un día se repetían la fecha y las advertencias sobre los compromisos. Se dejó el resumen sobre la lista y los compromisos junto a las ideas, preservando los avisos de operaciones pendientes. Se retiró un subrayado adicional del PIN en Android y, en la 183, se ocultó 日本 en Beneficios. La 184 restituye esta última marca por pedido expreso. Gastos ahora respeta la moneda del servidor al abrir sin generar una escritura y usa el mismo subtítulo que Carpeta. El Diario usa el nombre del viaje cuando se puede obtener para el perfil activo y evita repetir la ciudad de los grupos homogéneos.

La evidencia de esta fase se encuentra en la carpeta local ignorada `artifacts/kyoto-pase`. La API corrió en `127.0.0.1:5289` con PostgreSQL 17 aislado. Se deshabilitaron ventas, correo, OpenAI, Google Places y Routes del servidor. Se usaron exclusivamente perfiles de prueba. La conexión del APK se hizo por `adb reverse`. No se incluyeron PIN, correos, credenciales ni documentos personales en las capturas. No se usaron el Samsung ni servicios de producción. La verificación del mapa corresponde al SDK nativo.

| Comprobación | Resultado |
| --- | --- |
| `candidate183` y `snapshot183` | SHA-256 del manifiesto de fuentes `69A69F9ADA5143A31CC1262E77162DEA14EB3B04F716DAB89E74DF38818D57D1`, idéntico antes de las pruebas y al compilar. Incluye las fuentes móviles, Shared, pruebas y proyectos auxiliares. |
| `qa183-full.trx` | 1.354 correctas, 0 fallos, 0 omitidas. Salida 0. |
| `qa183.log` | Release Android x64, perfil interno. Salida 0, sin errores, 263 avisos XC0025. Son 19 más que en la referencia. Corresponden a enlaces con Source explícito sin compilación habilitada, por decisión del proyecto. Ningún otro tipo de aviso. |
| `com.yuku.travelcompanion.review-Signed.apk` | Código de versión 183. SHA-256 `F10B4844D17A12ECD9E99497F953AB196A104D31D770927E2CAA81103EE4844E` verificado en disco y en el APK instalado. El perfil de pruebas apunta a la API local, el binario x64 es para el emulador. |
| `ios183-compile.log` | Compilación administrada de iOS en Windows. Salida 0, sin advertencias ni errores. Sin archivo firmado ni ejecución en iOS. |
| XML y recursos | 18 XAML modificados, 34 SVG y los dos RESX analizados sin error. Las 1.285 claves de cada idioma coinciden, sin duplicados, diferencias de argumentos ni imágenes Kyoto faltantes. |

## P7.4 · Candidato 184 de la revisión visual

El único cambio de fuente entre las compilaciones 183 y 184 es `Pages/PaywallPage.xaml`. Se mantiene el titular `KyotoMasthead` a la izquierda y se restituye `日本` a la derecha de Beneficios del pase, con el tratamiento de la bienvenida. Es decorativo. Se oculta al abrir el PIN en la bienvenida y se omite en las demás vistas. Beneficios es una pantalla adicional a los 23 marcos. El pedido posterior del usuario determina esa excepción.

El manifiesto de fuentes `sources.sha256` de `snapshot184`, `candidate184` y `real184-start` tiene SHA-256 `533913A6C8E4C37DA7F6189CE466C000F4A139601F15253E87E1C38C247F2AC4`. Los controles XML y de referencias de imagen se repitieron con el mismo resultado. Los dos perfiles Android comparten fuentes. La prueba nativa corresponde exclusivamente al binario interno.

| Comprobación | Resultado de la 184 |
| --- | --- |
| `qa184-full.trx` | Suite móvil en Release. Salida 0. 1.354 correctas, 0 fallos, 0 omitidas. |
| `qa184.log` | Android x64 de revisión. Salida 0, 0 errores, 263 avisos XC0025. |
| `com.yuku.travelcompanion.review-Signed.apk` | SHA-256 `5C9333CF5760BCC5E11824B42230D79C02A64CC6A37C9F7521C298A59145AF8F` cotejado con el instalado en el emulador. Solo para el laboratorio local. |
| `ios184-compile.log` | El primer restore propagó iOS a Shared y falló con NU1101. La restauración del móvil con `--no-dependencies` y Shared por separado permitió compilar el destino administrado de iOS en Windows. Salida 0, sin avisos ni errores. Sin firma, ejecución ni validación visual de iOS. |

### Comandos de cierre

Desde la raíz, cada perfil de compilación tuvo su propia salida. Para la 184 se usó la caché NuGet local, sin auditoría de red. Los diagnósticos completos quedaron en los archivos de la carpeta de evidencias.

```powershell
$root = Join-Path $PWD 'artifacts/kyoto-pase'
$mobile = 'src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj'
$shared = 'src/TravelCompanion.Shared/TravelCompanion.Shared.csproj'
$common = @('-p:NuGetAudit=false', "-p:RestoreSources=$HOME/.nuget/packages", '--verbosity', 'minimal', '--disable-build-servers', '-m:1')
dotnet test tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj -c Release --artifacts-path "$root/logic" @common --logger 'trx;LogFileName=qa184-full.trx' --results-directory $root
$flags = @('-p:AndroidPackageFormats=apk','-p:ApplicationVersion=184','-p:_DisableParallelAot=true')
$qa = @('-p:TravelCompanionInternalTesting=true','-p:RuntimeIdentifier=android-x64')
$real = @('-p:TravelCompanionBeta=false','-p:TravelCompanionInternalTesting=false','-p:TravelCompanionApiBaseUrl=https://travelcompanion-api-57dw.onrender.com')
$env:DOTNET_PROCESSOR_COUNT='3'
foreach ($name in 'qa184','real184') {
    $out = Join-Path $root $name
    $profile = if ($name -eq 'qa184') { $qa } else { $real }
    dotnet restore $mobile -p:TargetFramework=net10.0-android -p:Configuration=Release --artifacts-path $out @common @profile @flags
    dotnet restore $shared --artifacts-path $out @common
    dotnet build $mobile -f net10.0-android -c Release --no-restore -p:Deterministic=true --artifacts-path $out @common @profile @flags
}
dotnet restore $mobile --no-dependencies -p:TargetFramework=net10.0-ios -p:Configuration=Release --artifacts-path "$root/ios184" @common
dotnet restore $shared --artifacts-path "$root/ios184" @common
dotnet build $mobile -f net10.0-ios -c Release -t:Compile --no-restore -p:ArchiveOnBuild=false -p:BuildIpa=false --artifacts-path "$root/ios184" @common
git diff --check
git diff --cached --check
```

### Android 184 de referencia, sin distribuir

Compilado con el perfil normal para el pedido de entrega. `real184.log` finalizó con código 0, 0 errores y 263 avisos XC0025. El APK `real184/bin/TravelCompanion.Mobile/release_net10.0-android/com.yuku.travelcompanion.app-Signed.apk` pesa 43.223.641 bytes y su SHA-256 es `A84551A03BB3EEE9711FA56E13EE91F2324CE77A69024EFB3C88DD4BE43AA1E4`. `aapt dump badging` confirma `com.yuku.travelcompanion.app`, 1.0 (184), mínimo 23, destino 36. `apksigner verify --verbose --print-certs` validó v1/v2/v3 con el certificado local que se usó en la 179. La 179 es `.beta`, por lo tanto se instala por separado y conserva su propio almacenamiento. No se modificaron versiones del proyecto ni credenciales.

Se inspeccionó el ensamblado móvil empaquetado dentro de `libassembly-store.so` en arm64-v8a y x86_64. Se verificaron 107 bibliotecas AOT por arquitectura y el único atributo `TravelCompanionApiBaseUrl` apuntaba a `https://travelcompanion-api-57dw.onrender.com` en ambas. Corresponde a la API principal usada por TestFlight. No se arrancó ese APK ni se realizaron operaciones en ese servidor. Esta verificación identifica el destino de las solicitudes. No certifica el estado del servicio, sus datos, las compras o el funcionamiento de los mapas con la identidad de distribución.

## Regresión de Free · V2.01 a V2.11

Sobre Android 36 en el AVD aislado de 1080 × 2400 a 420 dpi, con escala al 100 %. Se vaciaron únicamente los datos del paquete de revisión. La interfaz se ejercitó con el idioma de la aplicación, manteniendo el sistema intacto. Los sufijos de captura se refieren a los archivos PNG locales con prefijo `184-es-` o `184-en-`. Los fondos de mapa son del SDK y los nombres y los totales proceden del laboratorio.

| ID | Resultado observado en Android | Evidencia |
| --- | --- | --- |
| V2.01 | Bienvenida con Fuji, acciones de inicio y PIN, marca y 日本. | f01 |
| V2.02 | Selector de ciudad y filtros arriba. Sin botón de armado bajo el mapa. | f02 |
| V2.03 | Ficha libre con flechas y calendario. Volver de la edición recupera el detalle. El registro usado no tenía una descripción larga. | f03, f07-calendar |
| V2.04 | El candado muestra la ficha de pase y las dos acciones. Sin nombre del sitio, categoría, calendario o destino externo. La pestaña de beneficios devuelve a la ficha con Atrás. | f04, pass |
| V2.05 | PIN en hoja con X junto al título, sin 日本. Cerrar recuperó la bienvenida. | f05 |
| V2.06 | El cambio a Osaka sin gratuitos abrió la alternativa de ciudad. Fue posible volver a Kyoto. | f06 |
| V2.07 | Inicio con fechas, primera ciudad, otra ciudad y hotel opcional. Se canceló sin guardar. | f07 |
| V2.08 | Acceso al formulario desde el calendario y desde Viaje tras cancelar. | f07-calendar, f07-tab |
| V2.09 | Inspección de controles, etiquetas y áreas de 48 dp, con navegación y retorno. Parcial en lecturas asistidas, foco exhaustivo y texto extenso. | f01–f07, árbol Android |
| V2.10 | En Free se ve Pase Japón. Con PIN aparece Cuenta, cambia el catálogo y se montan las vistas del viaje. Se comprobó salida de sesión. | pass, 05, 16 |
| V2.11 | En Kyoto se observaron 2 lugares libres y 63 con pase. Se recorrió un grupo hasta el candado. El filtro para volver a gratuitos es reversible. | f02, f04, filter, mixed |

## P7.5 · Comparación nativa de Una semana en Japón

Comparación del candidato 184 antes de corregir el retorno al itinerario. Cada número identifica una vista y su captura local `184-es-NN.png` y `184-en-NN.png`, con las excepciones indicadas. Comparación visual de Android al 100 %. Para iOS todas las filas quedan bloqueadas por falta de un entorno Mac con firma y dispositivo o simulador. Los nombres de lugares, las fechas y el número de resultados provienen del servicio de pruebas. Los números de nodo corresponden al archivo de Figma `IJ9IXKITMuQbBQEdwnpscH`.

| Vista | Marco | Recorrido y diferencias |
| --- | --- | --- |
| 01 Fechas y hoteles | 71:2182 | El perfil sin viaje aterrizó en la sección antes seleccionada de Gastos, vacía y sin contenido de otro usuario. Al abrir Itinerario se presentó el formulario. La captura del alta es `01-setup`. En español se agregó una segunda ciudad (`01-two`) y se cerró sin guardar. |
| 02 Itinerario | 71:2240 | Se recorrió el 8 de abril con hotel, franja vacía y reserva de las 12:30. El 10 se vieron Osaka y el hotel Namba. En los viajes del 7 al 20 y del 7 al 27 se deslizó la tira y se seleccionó el último día de cada uno. Ambos mostraron el segundo tramo y el hotel correcto (`start14`, `end14`, `start21`, `end21` en ES). |
| 03 Planificar | 71:2377 | Desde el día 8 se comprobó la fecha, los controles de duración y preferencias y la generación contra la API local. No se generaron todas las combinaciones en Android. |
| 04 Propuesta | 71:2419 | Los compromisos aparecen separados de las ideas y del aviso por franja. Al deseleccionar y seleccionar, la acción cambió de tres a dos y de nuevo a tres. Al cancelar, el viaje de siete días siguió con revisión 4 y tres actividades en la base. Al confirmar tres ideas en EN la revisión avanzó de 4 a 5 y quedaron seis actividades con seis identificadores distintos. La reserva y el tren permanecieron una vez cada uno (`184-en-apply`, `184-en-trip`). |
| 05 Mapa | 72:2342 | Mapa nativo de pago, categorías, ciudades y búsqueda. La densidad del catálogo sintético provocó superposición de pines al alejarse. La tira horizontal admite más filtros y ciudades que el ejemplo. |
| 06 Ficha | 72:2485 | La flecha avanzó de la ficha 26 a la 27 de 65 en español. Título, lugar, minutos, acceso a favoritos, calendario y mapa externo. Los datos no incluyen las fotografías o textos extensos de la referencia. |
| 07 Sumar visita | 72:2628 | El calendario tomó el lugar seleccionado, la ciudad y la fecha. Cancelar devolvió al mismo lugar y contador sin escribir una visita en ES. En EN, guardar la visita del día 7 produjo la revisión 6 y siete actividades distintas. Se detectó el retorno incorrecto a Gastos que se detalla en la revisión 185. |
| 08 Reserva | 72:2675 | Desde la agenda se abrió la reserva en Gion, con ubicación y acciones reales, y se volvió desde el planificador de ruta. |
| 09 Llegar a tiempo | 74:2655 | Se verificó el hotel de origen, el destino, la hora local y el control del margen. El laboratorio no consulta al proveedor de rutas. La hora calculada se probó con dobles. |
| 10 Asistente | 74:2727 | La primera captura del menú coincidió con la carga. La repetición tras habilitar los controles mostró la conversación con contexto de fecha y ciudad (`184-es-ask`). No se enviaron preguntas a un proveedor externo. |
| 11 Carpeta | 74:2796 | Accesos de viaje y documentos. El estado pendiente de una categoría depende de los adjuntos, de su estado manual y de las reservas elegibles. Tener un nombre de hotel en el tramo no equivale a disponer de su archivo. |
| 12 Traslado | 74:2925 | Se abrió el tren del 10, de 09:00 a 09:45, y se canceló. Se usaron las ciudades y el destino del servicio. El texto «Japon» sin tilde proviene del dato de laboratorio (`TripDestination`). |
| 13 Gastos | 77:2813 | Se observó el estado sin gastos y la organización del panel. Los totales y el tratamiento del cambio se comprobaron con pruebas de lógica. |
| 14 Diario | 77:2905 | Se vio la actividad vinculada al viaje en el listado y se creó un borrador separado del grupo del día. El título del viaje es dinámico. |
| 15 Recuerdo | 77:2981 | Se escribió con el teclado, se cerró con la X y se eligió continuar más tarde. Se volvió desde otra pestaña, se recuperó el texto completo y se guardó. PostgreSQL pasó de cero a una entrada libre en V7. Evidencia ES en `keyboard`, `draft`, `resume`, `journal-save`. |
| 16 Cuenta | 77:3026 | Cuenta, viaje, privacidad, sesión y controles disponibles según perfil. En ES se desplegaron preferencias, se cerró sesión y se cambiaron perfiles. No se enviaron correos ni se ejecutaron operaciones destructivas. |

## P1.4, P3.4 y P6.4 · Corrección posterior a la comparación

En la 184, desde Gastos → Mapa → lugar → guardar visita, la API confirmó el alta pero se volvió a Gastos (`184-en-07-save`). Al seleccionar Itinerario seguía seleccionado el día 8, aunque la visita se había guardado para el 7. El servidor tenía una sola fila nueva. La prueba de lógica anterior comprobaba la ruta y el parámetro `InitialDate`, pero la página retomaba el panel anterior antes de consumir la fecha.

En la 185 `SchedulePage` vuelve a Itinerario al recibir una fecha o cambiar el contexto de la sesión. Sigue siendo posible volver a la misma sección para el mismo perfil cuando la navegación no solicita un día. `ScheduleDayNavigation.CanResumePanel` se prueba con las cuatro combinaciones de fecha y contexto en `ScheduleDayNavigationTests`. Respecto de la 184 cambiaron únicamente `SchedulePage.xaml.cs`, `ScheduleViewModel.cs`, `ScheduleDayFilterViewModel.cs` y ese archivo de pruebas.

La primera prueba de desconexión de la 184 retiró el túnel de ADB mientras había conexiones persistentes. Se observó el guardado del recuerdo en servidor, así que **no** se contabiliza como guardado sin red. En la repetición se cerró el proceso del paquete de revisión, se retiró la redirección al puerto 5289 y se reabrió Free sin acceso a la API. Se mostró el mapa almacenado de Tokyo con 2 gratuitos y 64 con pase. Tras restaurar el túnel se eligió Kyoto, con 2 y 63. Capturas `184-en-nwbefore`, `184-en-nwoffline` y `184-en-nwreturned`. Se interrumpió el acceso a la API de la app, sin apagar el proveedor del mapa ni la red de la máquina.

### Comprobaciones de la 185

Se repitieron los comandos anteriores cambiando 184 por 185 en las propiedades y las rutas de salida. El filtro adicional fue `--filter "FullyQualifiedName~ScheduleDayNavigationTests|FullyQualifiedName~ItineraryEditorVisitTests"`. La huella SHA-256 de `sources.sha256` es `2B61DF00FE1C8F025D4E8069FA6B8570F577D85A22B164746F137976B1E1D69E`. El manifiesto incluye fuentes locales nuevas y los proyectos auxiliares. Las capturas de la 184 corresponden a su propio binario.

| Control | Resultado |
| --- | --- |
| `qa185-focus.trx` | 40 correctas, 0 fallos, 0 omitidas. Salida 0. |
| `qa185-full.trx` | 1.358 correctas, 0 fallos, 0 omitidas. Salida 0. Incluye las del filtro. |
| `ios185-compile.log` | Destino Compile administrado, salida 0, sin avisos ni errores. |
| `qa185.log`, `real185.log` | Android Release, salidas 0, sin errores, 263 avisos XC0025 en cada perfil. Son 19 más que en la base. No se modificó la política de compilación de enlaces. |
| APK interno 185 | `com.yuku.travelcompanion.review` x64. SHA-256 `042262CE9B3CC78F2C5C762C4651EC7834AF1FBF38139B69324A67E768613DDD` cotejado en disco y en el AVD, con datos de app limpios. |
| APK normal 185 | `real185/bin/TravelCompanion.Mobile/release_net10.0-android/com.yuku.travelcompanion.app-Signed.apk`. 43.227.737 bytes. SHA-256 `59A4A9FA49128EA5BDCACB6B64ABAD492871D168486ADC57E989691A4708E7C1`. Firma v1/v2/v3 válida, certificado de la 179, paquete normal distinto de la beta. Mínimo 23 y destino 36, tráfico en claro deshabilitado. |
| API del APK normal 185 | Se repitió la lectura de los dos ensamblados empaquetados, con 107 bibliotecas AOT por arquitectura. Los dos contienen `TravelCompanionApiBaseUrl=https://travelcompanion-api-57dw.onrender.com`. Los binarios móviles coinciden con la salida del enlazador, SHA-256 `9B88B141FE9A9D5EC18B65FA7321EFC566998496C4BF294242BADAB2F7EB0AFA`. Sin conexión al servicio principal durante las pruebas. |

### Repetición nativa con la 185

- **Free V2.01–V2.11**. Se repitieron las siete vistas en español desde datos limpios. Se probó cancelar el formulario desde calendario y Viaje, alternar ciudades, abrir ambas fichas, entrar y salir de Beneficios, revertir filtros y activar un perfil de pago. La primera secuencia rápida de toques sobre el grupo terminó en el mapa sin ficha. Al esperar la animación se llegó al candado, sin información del lugar. Se comprobó `日本` en la bienvenida y en Beneficios, en la misma altura que la marca. Se ocultó con el PIN. El encabezado común comenzó a 69 px de la izquierda y 165 px del borde superior de la pantalla en la mayoría de vistas, a 202 px en la bienvenida. Capturas `185-es-f01` a `f07`, `pass`, `filter`, `mixed`, `f07-calendar` y `f07-tab`.
- **P1.3, P1.4, P3.1, P3.3, P3.4**. Perfil de 14 días. Se abrió Gastos tras seleccionar otro día. Desde el mapa se eligió Kyoto, se pasó a la siguiente ficha y se guardó para el 7 de abril. Se abrió Itinerario con el día 7 seleccionado, el hotel y la visita en la tarde. El viaje pasó de revisión 3 a 4 y de dos a tres actividades. Había tres identificadores diferentes y un solo tren. Quedó corregido el fallo observado en la 184. Evidencia `185-es-02`, `13`, `05`, `06`, `07` y `07-saved`.
- **P0.2, P1.1, P1.2, P5.2, P6.4**. De Carpeta se pasó a Diario y se regresó a Viaje. Se recuperó Carpeta para el mismo perfil. Tras dejar Gastos, salir y acceder con otro PIN sin viaje, Viaje abrió directamente Fechas y hoteles, sin el panel anterior. Se escribió un hotel manualmente, se comprobó el nombre en el resumen y se canceló el alta. Al cerrar sesión reapareció la bienvenida (`185-es-hotel-manual` y `185-es-finish`). Evidencia `185-es-11`, `14`, `11-resume`, `01-setup` y `hotel`.

## Alcance y límites del cierre

Los 32 criterios tienen implementación y comprobación de código o prueba focalizada. La **validación nativa es parcial**. Se recorrieron las 16 vistas del Pase y las siete de Free en ES y EN en el candidato 184, y en el 185 se repitieron Free y los recorridos afectados por la corrección. La suite enlaza lógica y no es una prueba de XAML. Las capturas son de laboratorio y no se publican. Las láminas de Figma se usaron en lectura.

- P0–P1 y P6. Repetir en entorno aislado con perfiles curados, de lectura y con varios viajes. Revocar acceso durante una solicitud, caducar la sesión al reanudar, alternar contexto con edición abierta y verificar recuperación tras volver a entrar. Se ejercitaron con dobles los casos de acceso, conflictos y cancelación que no se forzaron en el AVD. Faltan una edición completa de fechas y hoteles con un cambio de mes y una prueba nativa de búsqueda tardía.
- P2–P4. La respuesta perdida tras guardar (P2.3) está cubierta con dobles. Para verificarla en Android interceptar solo el acuse en la API de laboratorio, reintentar y comparar revisión e identificadores. Repetir favoritos sin red y revocación durante la consulta (P3.2). Quedan variantes de paginación, sustitución de ideas, permisos de ubicación, ausencia de Google Maps y proveedor de rutas habilitado.
- P5–P6. El laboratorio no suministró acceso a documentos curados ni proveedores externos. P5.3 y P5.5 requieren repetir en dispositivo la descarga interrumpida de archivos y el gasto sin conexión con conflicto. Quedan fotos, álbum, reintento remoto del diario, exportaciones, cuota agotada y errores de proveedor del asistente. Los casos con dobles constan por fila. No se hicieron ventas ni envíos reales.
- P7. Para iOS repetir el recorrido con Mac, un destino iOS y una API de ensayo accesible por HTTPS. Comparar área segura, teclado, símbolos, mapas y retorno. No hubo validación nativa de iOS, pruebas al 150 % ni lector de pantalla. Se respetaron las preferencias del usuario y no se tocó el teléfono.
- Para un ajuste visual futuro conviene revisar el subrayado nativo sumado a la línea del diseño en algunos selectores de fechas, horas y duración, y medir la legibilidad de pines solapados con el catálogo definitivo. No se observaron recortes de las X ni de las acciones principales que impidieran usarlas al 100 %. No se igualaron las coordenadas del ejemplo ni se inventaron estaciones o trayectos.

El manifiesto de fuentes coincide en `snapshot185`, `candidate185`, `real185-start` y `final185`. El índice se mantuvo idéntico al de `initial` (huella del listado `34687BF6E1654A86B4EDD948C589E86EC2C0C506BE144BAC31AD2760F17FC5D3`). `git diff --check` y su variante `--cached` devolvieron 0. Hay 95 archivos con diferencias de contenido y 37 archivos nuevos, incluidos 34 SVG, dos archivos de pruebas y este informe. Git también puede mostrar `JournalPage.xaml.cs` por finales de línea de Windows sin diferencia de contenido. No se modificaron el backend, los contratos, la infraestructura ni main durante el trabajo del Pase. Sin commit, push ni deploy de estos cambios.

Se cerraron el emulador y los servicios temporales de API y PostgreSQL. Se retiró la redirección de ADB y se comprobaron los dos puertos sin escucha. La revisión automática bloqueó por política el borrado recursivo de los dos directorios temporales del laboratorio. Quedaron en `%TEMP%` como `YukuPaseLab_0bbce70e831e` y `YukuPaseAvd_0bbce70e831e`, fuera de Git y de la entrega. Contienen datos de laboratorio y deben permanecer locales.

## Entrega posterior al cierre

Por solicitud del usuario se subió únicamente `YUKU-Japan-1.0-185-Android.apk` a su unidad de Google Drive. La lectura posterior confirmó tamaño, tipo APK, acceso sin compartir y coincidencia del SHA-256 completo con el APK normal 185 del cuadro anterior. La descarga no sustituye la aplicación beta 179. La versión normal no se ejecutó en el teléfono ni contra la API principal durante esta validación.

## Refinamientos tras las cinco capturas de la 185

La revisión siguiente sustituye los selectores de V2.02 y V2.11 y la tarjeta especial de tarde vacía de P7.1. La evidencia de la 185 queda como referencia histórica. Se conserva el acceso de cada perfil. Los estados distinguen implementación y pruebas automáticas de la evidencia nativa, limitada a los recorridos indicados más abajo.

| ID | Cambio y flujo | Prueba | Estado |
| --- | --- | --- | --- |
| R1 | Fichas de mapa con esquinas superiores de 30 dp y más mapa visible | Medir mapa y acciones, revisar créditos, desplazamiento y cierre | Implementado y probado. Android parcial |
| R2 | Mapa Free siempre mixto, sin selectores | Pines, privacidad, navegación y retorno a lugares gratis | Implementado y probado en Android |
| R3 | Ocultar temporalmente «Un plan para ahora» y atenuar días con pase | Visibilidad, fecha accesible y control de permisos | Implementado y probado en Android |
| R4 | Sugerencias de lugares de la prueba gratuita | Catálogo permitido, caché, resultados externos, hoteles y pago | Implementado y probado. Alta Free en Android, hoteles y Pase en pruebas automáticas |
| R5 | Propuestas sin el bloque de leyendas de la captura | Fechas con y sin ideas, reservas, vacíos y errores | Implementado y probado. Propuesta de tres días en Android |
| R6 | Igualar las franjas sin actividades | Cuatro momentos, alta por momento y solo lectura | Implementado y probado. Cuatro franjas visibles y alta de tarde en Android |

### Pruebas sobre los cambios de las capturas

- Se usó Figma en lectura. Las fichas 42:2025, 42:2051 y 72:2485 limitan la altura a 306 dp para un lugar y 283 dp para el Pase. La app usa ese máximo o un 46 % del área disponible, con desplazamiento interno y un mínimo de 68 dp para el cuerpo. Si la descripción es breve, la ficha se contrae. Las esquinas superiores son de 30 dp.
- La excepción de Tarde venía de reproducir el componente 78:3016 solo en esa franja. Se adoptó la vista de itinerario 71:2240 para las cuatro franjas. Se muestra «Agregar un plan» al poder editar y «Libre» en lectura. El acceso desde el mapa se conserva.
- El alta Free exige elegir una recomendación. Se ocultaron los campos manuales y la indicación de lugar opcional en ese modo. Con catálogo válido se filtra por destino y acceso sin paquetes. Sin caché solo se admite una referencia YUKU consistente. El endpoint de autocompletado Free de visitas no deriva búsquedas a Google. Se mantiene la validación del servidor al guardar. Se conservaron los flujos de hoteles y Pase.
- Quitamos las leyendas redundantes de agenda, propuesta y editor. Permanecen la información de reservas y conflictos, las cuotas, los errores recuperables y el aviso de preparación sin conexión. El acceso rápido está oculto mediante `ShowQuickPlanShortcut`, tanto en Viaje como en Asistente.

### Comprobación nativa con datos sintéticos

Se actualizó el paquete de revisión a la 188 en el AVD Yuku_Pase, a 1.080 × 2.400 px y 2,625 px/dp. Las capturas con prefijo 188 corresponden al APK de revisión con SHA-256 `C3A6435E9270A075E4B847D3F8CE71DCE0230E89DFF899CD1CAEE76787805993`. Fue instalado en el emulador y verificado por huella. Se usó la API local de la prueba de la 185. El nuevo comportamiento del controlador se verificó aparte en las pruebas HTTP de la API actual.

- **R1 y R2.** En `188-kyoto.png` el mapa va de y=434 a y=2169, con dos lugares gratuitos y 63 con pase, sin selectores. En `188-freecard.png` la ficha breve comienza en y=1655 y deja 1.221 px visibles de mapa, con esquinas curvas, atribución, zoom y botones de 48 dp. En `188-locked.png` comienza en y=1493. Se abrió un grupo y un pin bloqueado, se comprobó la ficha genérica sin datos del lugar, el retorno a los gratis y el cierre con Atrás.
- **R3 y R6.** En `188-schedule.png` se ven siete fechas sin emoji, tres habilitadas y cuatro atenuadas. Se ven las cuatro franjas con la misma acción. La cuarta fecha abrió la explicación del límite sin permitir edición (`188-dim.png`). El acceso rápido está ausente tanto en agenda como en `188-assistant.png`.
- **R4.** Desde Tarde se abrió el editor con Tarde preseleccionada. Se intentó guardar sin elegir, se buscó «Ramen» sin resultados y «Gion» ofreció una única galería gratuita. Al elegirla se completaron título y lugar. «Guardar visita» la dejó en Tarde. Ver `188-edit.png`, `188-missing.png`, `188-outside.png`, `188-suggest.png`, `188-choice.png` y `188-saved.png`.
- **R5.** En la propuesta de tres días generada antes del alta se vieron directamente las dos ideas de Kioto y «Agregar 2 planes», sin texto repetido de las otras fechas. Ver `188-ideas.png`.
- **R1 y R5.** En el perfil de Pase de siete días, `188-paidcard.png` mostró esquinas redondeadas y un texto que repetía la categoría «Museo». Se compartió la regla de Free para retirar la repetición sin eliminar una descripción distinta. Se agregaron cuatro casos en `PaidMapViewModelTests`. Es el único cambio funcional posterior a la pasada de la 188. Los flujos de agenda, editor y propuestas no cambiaron.

### Evidencia reproducible de la 189

En `artifacts/kyoto-refine` quedan los registros locales y capturas. Compilación y pruebas en Release con paquetes locales y sin modificar las dependencias.

- `dotnet test tests/TravelCompanion.Mobile.Tests -c Release` pasó 1.372 de 1.372. Ver `qa189-full.trx`. La primera pasada detectó que se había perdido el aviso de viaje no preparado sin conexión. Se corrigió y se probaron ambos estados. Se actualizaron dos aserciones de traducción que referían al subtítulo retirado.
- `dotnet test tests/TravelCompanion.Api.Tests -c Release --filter "FullyQualifiedName~FreeBuilderTrialTests|FullyQualifiedName~PlacesController|FullyQualifiedName~Autocomplete"` pasó 68 de 68 con PostgreSQL 17 de laboratorio en loopback. Ver `api189.trx`. Se repitieron con base local los 15 casos omitidos en la pasada anterior.
- `dotnet build src/TravelCompanion.Mobile -c Release -f net10.0-android -p:TravelCompanionInternalTesting=true -p:RuntimeIdentifier=android-x64 -p:AndroidPackageFormats=apk -p:ApplicationVersion=189` terminó con 0 errores y 258 advertencias XC0025. Ver `qa189.log`. Se instaló el APK firmado de revisión en el emulador y se verificó la huella SHA-256 del paquete instalado `3AB6799A35021F1C097A0B6D19194CB3611E0225ED7D8463EE08CADB9463C3A1`.
- `dotnet build src/TravelCompanion.Mobile -c Release -f net10.0-ios -t:Compile -p:ArchiveOnBuild=false -p:BuildIpa=false` terminó sin errores ni advertencias en Windows. Solo compilación administrada. Las 1.282 claves de cada idioma coinciden, incluidos los argumentos de formato. Se comprobó el XML de las vistas y recursos modificados.
- El SHA-256 del manifiesto de fuentes de la app, API, biblioteca compartida y pruebas fue `3A3D9091DBEB2C6D0B05DF5C8B22D70C2E43BD32CBD840AA4469DC8952348640` en `candidate189`, `snapshot189` y `final189`. El índice se mantuvo sin cambios.

En la 189 se repitieron los recorridos afectados por el último cambio. En Free se recuperó la visita guardada al reabrir el viaje, se comprobó el mapa mixto, la ficha gratuita, el pin con pase sin información del lugar, el retorno a los gratis y el cierre con Atrás. Ver `189-return.png`, `189-kyoto.png`, `189-freecard.png`, `189-locked.png` y `189-backfree.png`. En el viaje de Pase de siete días se revisó el mismo lugar de Gion. La categoría se leyó una sola vez y el inicio de la ficha pasó de y=1437 a y=1519, recuperando 82 px en este emulador. Se probaron el botón siguiente y Atrás. Ver `189-paidcard.png`.

La comprobación nativa es parcial. El catálogo sintético no reprodujo la descripción extensa de la primera captura. Falta verificar desplazamiento con una descripción de esa longitud, modo oscuro y la ejecución nativa de iOS. Se usó el emulador en español sin cambiar escala, sin pruebas al 150 % y sin TalkBack. No se usó el teléfono, no se cambió Figma ni se distribuyó la compilación local. La API y la app modificadas quedan sin publicar.
