# M11-00 · Validación de la beta MAUI 10 en el Samsung

19 de diciembre de 2026 · [Plan y criterios](maui-net11.md) · [Matriz de beta interna](../../PLAN_MEJORAS_04.md)

**Validación parcial.** El candidato instalado es el APK 162 de MAUI 10. En 162 se verificó la búsqueda en español. La mayor parte de la matriz corresponde a versiones anteriores. En el Samsung pasaron A01, el cambio de titular entre los tres viajes y las comprobaciones del zoom y de la barra de Google. Se corrigió también la demora en actualizar la agenda tras aceptar ideas. La creación inicial se hizo en 155 y la recuperación de los tres viajes con instalaciones limpias e independientes en 156 y 159. Quedan pendientes el 150 %, casos de acceso restringido, pruebas con datos nuevos y la revisión final. A04 se difiere a pedido del titular. No se inició la migración.

## Candidato y entorno

- Rama `codex/beta-https`, Git, [CI](https://github.com/JuanBZ92/TravelCompanion/actions/runs/50476990186) y último despliegue `live` de TravelCompanion Beta en Render coinciden en `9b4849baf6b65674b5adb9f5c6e6b35d1c097d24`. La compilación de la CI es evidencia previa. Se probó el APK HTTPS firmado de la beta, distinto del artefacto con dominio reservado.
- `com.yuku.travelcompanion.beta` 1.0 (155), SHA-256 del APK instalado `8F41D549468283AB8F96026B6A0EC26799069BE8EFCEC1114F136069CA181C7C`, igual al candidato de `artifacts/beta06/RESULTADOS.md`. Verificación con `adb shell pm path`, `sha256sum` y `dumpsys package`.
- SM-S948B, Android 17. Tamaño 1440 × 3120, densidad 600, escala 1, modo nocturno activo, rotación automática activa y orientación inicial 0. Sistema es-ES. Ubicación precisa y aproximada denegadas. Sin túneles ADB. Interacciones nativas por USB con el teléfono desbloqueado. Acceso por PIN sin biometría. TalkBack sin ejecutar por preferencia del titular.
- Comprobaciones con `render deploys list` solo en el servicio de beta, GET `/health` y `/health/ready` por HTTPS en `travelcompanion-beta.onrender.com`. Ambas 200, estado disponible y base OK. Evidencia local en `artifacts/beta06/physical/m11-00/`, fuera de Git. Los números citados son prefijos de capturas de la ventana de la app. Sin credenciales en el informe.

## Criterios de salida

| ID | Control | Resultado y límite |
|---|---|---|
| A01 | Escritura y reingreso por HTTPS | **Pasa** en Samsung. Control en 155, V14 en 156, V7 en 159 y 160. En 160 se confirmó 8 → 9 y un solo cambio efectivo. Se restituyó el nombre original en revisión 10. |
| A02 | Free, MAP-01/02 | **Parcial**. ES y EN al 100 % en 159 y 160. Salida sin red en 155, 156 y 160. Recuperación de Osaka en 159. Bloqueado al 150 % en ambos idiomas. |
| A03 | V7, V14, V21 y S03–S08 | **Parcial**. Tres reinstalaciones limpias por versión en 156 y 159. En 160 se probaron los tres PIN en una misma instalación. Altas originales en 155, edición sin red con reintento único en 156. S07 en laboratorio. Faltan estados remotos nuevos y condiciones de S06 y S08. |
| A04 | V7 independiente | Diferida por el titular. Pendiente de una persona ajena al desarrollo. |
| A05 | Revisión final | Parcial. Se restauró la base inicial en laboratorio y se reprodujeron los 383 insumos de 160 y cuatro archivos de pruebas. Sigue pendiente el cierre de los controles físicos. |

### A01 · Control

Sesión de comprobación independiente con acceso Builder. Antes, `GET /api/mobile/builder/setup` y `GET /api/me/schedule` confirmaron revisión 2 y una actividad. En el teléfono se abrió el viaje con PIN, se añadió «QA M11 Control» el 12/05/2027 al mediodía y se pulsó Agregar dos veces seguidas. Se vio el botón desactivado durante el guardado. Otra sesión confirmó revisión 3 y dos actividades totales, una sola con el nuevo título y fecha. Se cotejaron titular, viaje e ID anterior mediante huella en memoria. Las sesiones auxiliares se cerraron. En el Samsung se cerró sesión, se volvió a ingresar con PIN y se vieron las dos actividades. Evidencia 33, 37–40.

**Dato para la próxima ejecución.** La comprobación anterior `Smoke-VerifiedBeta.ps1` asume que Control tiene como máximo revisión 2. El estado cambió deliberadamente. Evitar ejecutar el guion de altas sobre la misma base sin renovar los datos de prueba. Conservar la evidencia previa como histórica.

### A02 · Mapa Free sin cuenta

| Caso | ES 100 % | EN 100 % | ES y EN 150 % |
|---|---|---|---|
| Tokio. Tocar el azul superpuesto y el rojo directamente | 02–05. Galería 13/66 y ficha con pase 22/66 | 21–23. Mismas selecciones | Pendiente |
| Kioto. Repetir ambos toques | 09–11. Galería 12/65 y ficha con pase 22/65 | 27–29. Mismas selecciones | Pendiente |
| Flechas, cierre, Osaka y vuelta a Tokio | 06–08, 12–14 | 24–26, 30–32 | Pendiente |

- S01. Se vio cartografía real. El azul con tilde queda por encima de otros pines al abrir. La selección dorada conserva la tilde o el candado y queda visible sobre la ficha. Las fichas restringidas ocultan nombre y detalle. En un toque intermedio en Tokio la selección no cambió (04). Otro toque directo sobre un candado bien visible sí abrió la ficha (05). Los textos del catálogo sintético no necesariamente cambian de idioma.
- S02. Flechas 22 → 23 → 22 y cierre sin selección dorada residual. Tokio muestra 2 gratuitos y 64 con pase, Kioto 2 y 63, Osaka 0 y 65. Volver a Tokio restaura sus marcadores. Se ven la acción de 30 minutos y Cambiar PIN. Cinco salidas Free al inicio, incluidas pulsaciones dobles, con el mismo proceso. Atrás y reapertura tras la primera mantuvieron el inicio. La ciudad sin gratuitos tiene 65 marcadores y no cubre ciudad vacía.
- Primer ingreso en «Crear mi viaje» mostró error de conexión. Tras reintentar apareció «Primero, las bases» (01). Cancelar llevó al mapa. El acceso directo al mapa requiere ese paso. Al iniciar en inglés apareció transitoriamente Maui, Hawái, con aviso de que no había ciudades (15–16). Se recuperó con Tokio sin cambiar datos. Revisar la indicación de carga y el encuadre inicial si se reproduce. Sin causa de red confirmada.
- Idioma limitado a este paquete mediante `cmd locale set-app-locales`, comprobado por textos visibles y restaurado a la lista original vacía. Se verificó el reinicio en español. La beta carece de ajuste de escala propio. Se preservó la configuración global. No se computa 150 % mediante zoom.

**S02 sin red en 155.** Tras cerrar V21, Free no mostró datos privados. Con la red deshabilitada solo para la beta, elegir Kioto desde Tokio produjo un error recuperable. Restablecer el tráfico y pulsar Reintentar recuperó los 65 marcadores de Kioto, incluidos los dos gratuitos. En un segundo corte, el doble toque en Cambiar PIN volvió al acceso. Atrás y reabrir conservaron el acceso inicial en el mismo proceso (165–169). Al terminar se verificó la cadena desactivada y el paquete permitido.

### A03 · Registro de viajes y fallos

**V7 · 10–16 de mayo de 2027, Tokio.** S03 pasa en el Samsung sobre HTTPS. Tras abrir con PIN se mostró el mapa completo. Entrar en Viaje abrió el alta de fechas y hotel. Se eligió Sakura QA del catálogo, visita flexible D1 y cena D3 a las 19:00, sin recordatorio (41–58). La propuesta de 7 días mostró 27 ideas. Descartarla conservó revisión 3 y los dos IDs originales. Se generó otra propuesta de un día, se reemplazó la primera idea, se desmarcaron todas y se añadió una sola (59–69). Una nueva sesión confirmó revisión 4, tres actividades y exactamente una de catálogo, Ueno Galería QA 09.

Al modificar el nombre vinculado al catálogo se invalidó la dirección del proveedor, como prevé [BuilderSetupViewModel](../../src/TravelCompanion.Mobile/ViewModels/BuilderSetupViewModel.cs). Se ingresó una dirección manual y se corrigió otra vez el nombre. La dirección manual y los tres IDs se conservaron. Se verificaron revisión 6 y nuevo ingreso por PIN (71–77).

**Observación reproducible en la captura 66.** Al reemplazar Ueno Galería QA 11 por QA 09, la explicación de cercanía de Ueno Ramen QA 10 siguió citando QA 11. Revisar la vigencia del texto de la siguiente recomendación al reemplazar una parada. La selección guardada correspondió al ID esperado.

**S07 · INT-01/02.** Pasaron 39/39 casos enfocados en laboratorio sobre la base `9b4849baf6b65674b5adb9f5c6e6b35d1c097d24`. API 16, de ellos 14 sobre PostgreSQL 17.10 local y dos en memoria. Lógica móvil 23. Ningún fallo u omisión. En V7 dos envíos simultáneos dieron una reserva y un incremento. Tras perder acuses, clientes nuevos recuperaron los mismos ID y revisiones 2 y 3 para dos acciones distintas, con un recibo y un consumo. Otro contenido con la misma clave recibió 409. Cancelación previa sin alta. En V14 una segunda sesión cambió el tren durante la generación. Generación y aplicación obsoletas recibieron 409, la recarga conservó el cambio y se pudo regenerar. El reinicio de la cola se simuló en las pruebas móviles. El doble toque de A01 sí fue físico. No se inyectaron fallos en Render.

En copia temporal de `git archive`, SDK 10.0.401, paquetes de caché local, PostgreSQL descartable en loopback con TLS y SCRAM. Se cerraron el clúster y sus esquemas. Comandos resumidos por proyecto.

```text
dotnet restore <proyecto> --source <cache-local> -p:NuGetAudit=false --disable-build-servers --verbosity minimal
dotnet test <proyecto> -c Release --no-restore --disable-build-servers --verbosity minimal --filter <selección> --logger trx --results-directory <temporal>
```

Selección de API en FreeBuilderTrialTests, PostgresDayPlanReplacementTests, PostgresDayPlanTests y PostgresItineraryIdempotencyTests. Selección móvil en DayPlanClientTests, DayPlannerViewModelTests, ItineraryCreationRetryTests y MobileItinerarySyncTests. Los resultados de repeticiones de un mismo caso no se suman.

**V14 · 1–14 de junio de 2027.** S04 parcial. Alta por PIN desde Viaje. Se comprobaron Tokio D1–5, Kioto D5–10 y Osaka D10–14, con dirección y hoteles Sakura QA, Kamo QA y Namba QA. D5 y D10 mostraron la base de llegada. Trenes Tokio–Kioto de 09:00 a 11:15 y Kioto–Osaka de 15:00 a 15:45 (78–93). Al aplicar D1–7 quedaron 27 recomendaciones y ambos trenes en revisión 4. Al aplicar D8–14 se añadieron 28 recomendaciones. En revisión 5 se contaron 57 actividades y la huella de las 28 de la primera semana, ordenadas por ID, no cambió (94–99). Se abrieron D7 y D8. En D5 las sugerencias posteriores eran de Kioto. En D10 eran de Kioto antes del tren y de Osaka después. Cambiar la llegada a las 15:40 dejó la primera semana intacta en revisión 6 y conservó los 57 IDs (110–113). La variante de Osaka sin oferta requiere otros datos.

**Incidencia M11-00-R1 · Agenda desactualizada tras aplicar una semana.** El 10 de junio ya se había visitado para guardar el tren. Tras aplicar las dos semanas, D8, D9 y D11 mostraron ideas. D10 mostró «Libre» por la mañana y al mediodía y solo el tren por la tarde. Volver de D11 o de Mapa no lo corrigió (99–105). La búsqueda local encontró el ramen del día 10 (107) y `/api/me/schedule` confirmó el tren y cuatro recomendaciones para ese día, sin cambio de revisión. Pasados más de dos minutos desde el guardado del tren, al ir a D9 y volver a D10 aparecieron las ideas (108–109). Se observó inconsistencia temporal, sin pérdida en el servidor.

En el APK 155 se investigó la invalidación de bootstrap al aplicar una propuesta. [ScheduleViewModel](../../src/TravelCompanion.Mobile/ViewModels/ScheduleViewModel.cs#L1203) conservaba días del mismo viaje y [MobileTodayStore](../../src/TravelCompanion.Mobile/Services/MobileTodayStore.cs#L14) admitía dos minutos de vigencia. Se ensayó la aplicación desde otra fecha y el regreso inmediato sin esperar el vencimiento. El [cambio de R1](../../src/TravelCompanion.Mobile/ViewModels/DayPlannerViewModel.cs#L441) se documenta más abajo.

**Repetición controlada en V14.** Calendario del 10 de junio, revisión 6. Se visitó D10 a las 13:27:28 (hora de Madrid) y se volvió a D8. Se generó para D8–10 y se guardó únicamente Kawaramachi Galería QA 09 de D10 a las 13:28:23. «Ver en mi viaje» abrió D8. La agenda de D10 a las 13:28:31 y 13:28:38, y tras volver desde D9 a las 13:29:03, seguía mostrando solo QA 27 en la mañana (171–183). Las tres últimas capturas tienen idéntico SHA-256 sin la barra del sistema. Ambos endpoints ya tenían la actividad. `/api/me/schedule` mostró revisión 7, los 57 IDs conservados y un único ID nuevo. `/api/mobile/today?date=2027-06-10` devolvió 200, las cuatro franjas y los mismos cinco identificadores de recomendaciones del día, incluido QA 09. El tren se cuenta aparte.

A las 13:29:35 seguía visible la misma captura (184). Pasar a D9 y regresar a D10 a las 13:29:40 mostró QA 09 y QA 27 juntas (185). El servidor ya había confirmado y la nueva idea tardó en aparecer en la agenda. No hizo falta repetir el alta. Se toma esta comprobación como control negativo para la corrección.

**V21 · 1–21 de julio de 2027.** S05 parcial. Desde el alta por PIN se guardaron Tokio D1–8 (Sakura QA), Kioto D8–15 (Kamo QA), Osaka D15–18 (Namba QA) y Tokio D18–21 (Ueno QA). La revisión 1 contenía cuatro direcciones y ninguna actividad. Se cargaron dos trenes en D8 y D15 de 15:00 a 16:00 y una cena fija D20 a las 19:00. Evidencia 114–129.

| Semana aplicada desde el APK | Revisión | Ideas agregadas | Actividades acumuladas en la API |
|---|---|---|---|
| 1–7 | 5 | 28 | 31 |
| 8–14 | 6 | 28 | 59 |
| 15–21 | 7 | 27 | 86 |

Se contrastaron respuestas de sesiones independientes con una huella de los elementos de cada semana ordenados por ID. Las semanas anteriores permanecieron iguales al añadir la siguiente. D8 y D15 se planificaron al principio de la nueva ventana y el orden de las ciudades respetó los trenes. Al volver a Tokio se conservó Sakura QA al inicio y se usó Ueno QA desde D18. Se abrieron los límites D7/8 y D14/15, D18, D20 y D21 (130–142). Para comprobar R1 se visitaron D9 y D20 antes y después de sus respectivas semanas. En estos dos casos aparecieron las ideas correctas en el Samsung. Esta diferencia impide atribuir R1 a todo día visitado.

**Descarga.** En D21 se inició «Guardar para usar sin conexión». Al volver a Viaje apareció «Listo sin conexión» (145). Se inició otra descarga y se interrumpió cambiando de pestaña. Al volver se leyó «Descarga incompleta. Se conserva la última copia disponible» (147). El primer cambio de pestaña que llegó a mostrar «Listo» se computa aparte. El mensaje de disponibilidad por sí solo no acredita una lectura sin API.

El inicio en caliente de la beta conservó el aviso de descarga interrumpida. El D20 se cambió la hora de la cena de 19:00 a 19:30. Una sesión HTTPS independiente confirmó una cena, los 86 IDs anteriores, revisión 8 y las mismas huellas de D1–7 y D8–14. El reintento de descarga terminó en «Listo sin conexión» (148–153).

**Aislamiento de red para el ensayo físico.** Se comprobó que la cadena de diagnóstico de Android estaba desactivada, que los 682 paquetes del único usuario estaban permitidos y que la beta tenía UID exclusivo. Se usó `cmd connectivity set-package-networking-enabled` exclusivamente en `com.yuku.travelcompanion.beta` con `set-chain3-enabled` y restauración en el teléfono y en el controlador. Se comprobó `enabled/deny` durante el corte y `disabled/allow` al salir. No se desconectó el Wi-Fi o la red móvil.

En dos arranques en frío con el perfil inicial apareció la solicitud biométrica del sistema. Ambos quedaron fuera de la prueba de PIN. Se canceló el aviso visible, se ingresó con PIN sintético al recuperar red y se eligió «PIN o código por correo» en la cuenta V21 de la beta. El [texto de la app](../../src/TravelCompanion.Mobile/Localization/AppResources.es.resx#L1001) aclara que esta forma de verificar el acceso requiere conexión.

**S05 · Reanudación y edición sin red.** Se bloqueó el tráfico del paquete, se envió la beta a segundo plano y se reabrió con la sesión vigente. Se verificaron los días 1, 2, 8, 15, 18, 20 y 21, bases de las tres semanas y los dos trenes (154–156). D2 no se había abierto desde la descarga. La cartografía sin red queda fuera del criterio.

Se editó la cena del D20 para volver a las 19:00. Guardar durante el corte dejó el valor escrito visible y un aviso de conexión. En paralelo, una sesión independiente contra la API seguía mostrando la revisión 8 con la cena a las 19:30. Después de restituir la red se pulsó Guardar una vez. Se comprobó revisión 9, una sola cena a las 19:00 y los mismos 86 identificadores. Las huellas de las tres semanas volvieron a coincidir con las de la revisión 7. El estado de la descarga indicó que había una actualización disponible (157–163).

La copia se actualizó después de esa edición y se verificó «Listo sin conexión» a las 13:20 en la beta (164). Continuó disponible al reanudar. Tras el arranque en frío de V21 con la preferencia de PIN, la app mostró el inicio. En una segunda prueba se confirmó el PIN con la red del paquete bloqueada. Mostró «No podemos conectar en este momento» y mantuvo la agenda oculta. Reintentar tras restaurar la red abrió el día 1 del viaje con la descarga vigente. Es el comportamiento previsto para el acceso por PIN. No hay captura del teclado ni del PIN. Tras cerrar sesión, pulsar Atrás y reabrir la app se mantuvo el inicio. Free volvió a mostrar solo los marcadores públicos o restringidos (165).

**S06 y S08 en 155.** Inicio Free anónimo y sesiones independientes de Control, V7, V14 y V21. Se cerró sesión antes de cada cambio de titular. Cada alta partió de un viaje nuevo en el editor, sin datos del anterior en las pantallas revisadas. Esta primera ronda conservó la misma instalación. Las reinstalaciones se hicieron después en 156. Se ejercitaron teclado, fechas, horas, mapas, fichas, desplazamiento y estados de carga, error y reintento. La reanudación offline pasó con sesión vigente. En el teléfono quedan sin certificar revocación del permiso, expiración, solo lectura, respuestas tardías, dos viajes del mismo titular, textos ampliados y la totalidad de los objetivos táctiles.

**Regresión automatizada.** Sobre la misma revisión en un segundo directorio temporal se repitieron los comandos anteriores sin filtro para Mobile.Tests (1.042/1.042) y Shared.Tests (122/122). Sin omisiones ni fallos. Las 23 pruebas móviles enfocadas están incluidas en la suite completa. Entre las clases ejecutadas están FreeMapViewModelTests, FreeMapStoreTests, LocationServiceTests, BuilderSetupViewModelTests, ItineraryEditorTimeTests, TripCityScopeTests, OfflinePreparationTests, MobileItinerarySyncTests, OfflineCacheProtectionTests y SessionLogoutCoordinatorTests. Cubren, entre otros, ciudad vacía, caché y reintento, denegación de ubicación, cambios de base, sincronización, revocación y separación de sesiones en lógica. Pruebas independientes de los gestos en Android. Los TRX y la copia del segundo ensayo quedaron en `%TEMP%\tc-m11-check-1a508c8187934ee6958849c5921ffc8f` tras el rechazo de la limpieza recursiva por el entorno.

## R1 · Segundo candidato en MAUI 10

**Causa comprobada.** [Aplicar en el planificador](../../src/TravelCompanion.Mobile/ViewModels/DayPlannerViewModel.cs#L434) marcaba el arranque para recarga. Faltaba publicar las actividades confirmadas y retirar las vistas diarias en caché. Sin el evento, [la agenda](../../src/TravelCompanion.Mobile/ViewModels/ScheduleViewModel.cs#L2114) podía conservar los datos antiguos de otra fecha. La búsqueda y las dos lecturas del servidor permitieron descartar pérdida del alta.

**Corrección local.** Se reutilizó el flujo de [confirmación del editor](../../src/TravelCompanion.Mobile/ViewModels/ItineraryItemEditorViewModel.cs#L669). Se invalida la copia de Hoy y se publica la selección completa como una sola revisión. Si el acuse es anterior al viaje conocido, se conserva la revisión superior y se solicita recarga. Se verifica el contexto de la sesión antes de publicar y se conserva la confirmación aunque la pantalla se cierre. Sin cambios de contrato, proyecto ni backend.

| Comprobación | Resultado |
|---|---|
| Antes del cambio, dos pruebas de publicación | Falló la de [aplicación desde el planificador](../../tests/TravelCompanion.Mobile.Tests/DayPlannerViewModelTests.cs#L139). El [almacén](../../tests/TravelCompanion.Mobile.Tests/MobileItinerarySyncTests.cs#L207) ya podía publicar varias actividades y repetir el acuse sin duplicarlas. |
| Antes de proteger el acuse antiguo | Fallaron ambas variantes. Acuse 6, opciones 7 y caché 5 o 7. |
| Regresión focalizada final en Release | 161/161. DayPlannerViewModelTests, MobileItinerarySyncTests, BuilderSetupViewModelTests y MobileBootstrapConcurrencyTests. Incluye confirmación al salir de la sesión. |
| Suites completas en Release | Mobile.Tests 1.047/1.047, incluidas las 161. Shared.Tests 122/122 sobre las fuentes compartidas sin cambios. Cero omisiones. Los 16 casos de API corresponden al servidor original, sin modificaciones. |
| Android Release | Compiló con 0 errores y 210 advertencias XC0025 de bindings XAML con origen explícito. No se modificó XAML. `apksigner verify --print-certs` validó ambos APK y el mismo certificado. `aapt dump badging` confirmó el paquete, código 156, API de compilación 36, arm64-v8a y x86_64. |

**Cobertura adicional de laboratorio en la suite móvil.** S02 ciudad vacía y respuesta tras salir en FreeMapViewModelTests y FreeMapStoreTests. S06 incluye expiración y solo lectura en ItineraryEditorAccessTests, sesión o viaje anterior en ItineraryEditorContextTests, revocación en AssistantExpressFlowTests, aislamiento de la descarga en TripPreparationProgressTests y del día en TripDayContextTests. Son controles de lógica. Las pantallas nativas y las respuestas reales de Render se evalúan aparte.

### Reproducción del candidato local

Directorio `artifacts/beta06/physical/m11-00/r1/` fuera de Git. SDK 10.0.401, MAUI Controls/Core/Essentials 10.0.60, Java 21.0.8, ADB 36.0.0. El código de versión se pasó al compilar. El proyecto conserva 155. El identificador de Git por sí solo corresponde a la versión anterior.

| Archivo local | SHA-256 |
|---|---|
| TravelCompanion-beta-156.apk | `E93D54402782E20AF756FD429D2968F923F01510DF5F30F3A0275545CDEA59D5` |
| agenda.patch, diferencias de código y pruebas respecto de la base Git | `D587C31DB33D89F4F6AB58258BF55F7CAF8A776B9958FDEEB87392F3AC0692D6` |
| candidate-after.sha256, 382 fuentes e insumos | `95AB14DCF3742721DDD3F378C7CA89EB1A5CF40BC71A19033549CE7650EB26D8` |
| resolved-packages.txt, grafo resuelto | `1A1993974DCD9B3F8A87D760A391FD94B100BD70F03790D9840E9952B0B0A243` |

Los manifiestos anterior y posterior al build coinciden. El único cambio de los 382 archivos frente a 155 fue DayPlannerViewModel.cs. Se conservaron los TRX `before`, `old-receipt-before`, `regression`, `mobile-final`, `shared-release` y el registro `candidate.log`. Ejecución resumida, con la caché local de paquetes, sin auditoría online de NuGet.

```powershell
$out = 'artifacts/beta06/physical/m11-00/r1'
$mobile = 'src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj'
$common = @('-p:NuGetAudit=false', "-p:RestoreSources=$HOME/.nuget/packages", '--verbosity', 'minimal', '--disable-build-servers')
$beta = @('-p:TravelCompanionBeta=true', '-p:TravelCompanionBetaApiBaseUrl=https://travelcompanion-beta.onrender.com', '-p:AndroidPackageFormats=apk', '-p:ApplicationVersion=156')
dotnet restore $mobile -p:TargetFramework=net10.0-android --artifacts-path "$out/android" @common @beta
dotnet restore src/TravelCompanion.Shared/TravelCompanion.Shared.csproj --artifacts-path "$out/android" @common
dotnet build $mobile -c Release -f net10.0-android --no-restore --no-incremental --artifacts-path "$out/android" @common @beta
# Cada suite por separado, con nombre TRX único y --filter adicional en la ejecución enfocada.
dotnet test tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj -c Release --artifacts-path "$out/logic" @common --logger 'trx;LogFileName=mobile-final.trx' --results-directory $out
dotnet test tests/TravelCompanion.Shared.Tests/TravelCompanion.Shared.Tests.csproj -c Release --artifacts-path "$out/logic" @common --logger 'trx;LogFileName=shared-release.trx' --results-directory $out
```

### Comprobaciones independientes de la instalación

Se volvieron a verificar el SHA desplegado, `/health` y `/health/ready` (200, base OK). Antes de instalar 156 se inició y cerró una nueva sesión por cada alias sintético. Se comprobaron los siguientes puntos de partida, sin volver a generar los viajes.

| Alias | Revisión | Actividades | Otros controles |
|---|---|---|---|
| Control | 3 | 2 | Una sola alta QA M11 |
| V7 | 6 | 3 | Una recomendación y dirección de hotel presente |
| V14 | 7 | 58 | D10 con las cinco recomendaciones tanto en Hoy como en la agenda, un tren y un solo QA 09. Los 57 ID anteriores se conservan. |
| V21 | 9 | 86 | Cuatro estancias con dirección, 28, 29 y 29 actividades por semana |

**Ampliación S04 y S06 en laboratorio.** Nueve casos adicionales de API aprobados sin omisiones en el directorio temporal de la segunda ejecución. Se cotejaron las fuentes con la copia de Git antes de ejecutar. El [recorrido HTTP](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.BetaJourneys.cs#L19) ensayó V7, V14 con y sin oferta en Osaka y V21. En las fechas exclusivas de Osaka sin catálogo quedaron huecos. El contador de Google Places fue cero en las cuatro variantes. [DayPlanServiceTests](../../tests/TravelCompanion.Api.Tests/DayPlanServiceTests.cs#L311) confirmó que un catálogo vacío no consume una generación, que ambos modos sin edición no pueden generar o aplicar y que un permiso retirado impide aplicar. Se probó además la revocación por cierre de sesión repetido sin perjudicar otra cuenta. Resumen por caso en `r1/beta-extra-summary.txt`. No se retiraron permisos ni se cambió el catálogo de Render.

```powershell
$filter = 'FullyQualifiedName~FreeBuilderTrialTests.Beta_journey_preserves_each_week|FullyQualifiedName~DayPlanServiceTests.Empty_catalog_does_not_consume_generation|FullyQualifiedName~DayPlanServiceTests.Read_only_session_cannot_generate_or_apply|FullyQualifiedName~DayPlanServiceTests.Apply_rechecks_revoked_access_and_cannot_write_from_a_stale_session|FullyQualifiedName~FreeBuilderTrialTests.Logout_revokes_the_presented_token'
dotnet test tests/TravelCompanion.Api.Tests/TravelCompanion.Api.Tests.csproj -c Release @common --filter $filter --logger 'trx;LogFileName=beta-extra.trx' --results-directory $temporal
```

### Samsung · APK 156

Se cerró la sesión de V14, se comprobó la huella de 155 y se actualizó únicamente `com.yuku.travelcompanion.beta` mediante `adb install -r` del APK firmado. Instalación correcta. Código 156 y SHA-256 de `base.apk` idéntico al archivo preservado. El ingreso con PIN abrió el D1 (186).

**A01, S04 y R1-01/02 aprobados para la reproducción de V14.** De las 12 ideas para D8–10 se seleccionó solo Gion Galería QA 27 de la mañana de D10. Según las marcas de las capturas locales, la visita previa a D10 fue a las 13:57:24, la pantalla de guardado apareció a las 13:58:13 y la primera vuelta a D10 a las 13:58:21 ya mostraba Gion. Son 57 segundos entre las capturas de D10 y 8 segundos entre las de guardado y vuelta al día. Son intervalos del recorrido, no una medición de latencia de red. No hizo falta esperar 120 segundos ni actualizar manualmente. Al desplazarse se verificaron las otras dos actividades de la mañana, Kawaramachi QA 09 y QA 27 (187–198).

Antes del envío se comprobó revisión 7 con 58 ID. Tras el alta y nuevamente después de salir y volver a entrar por PIN (199–201), sendas sesiones independientes confirmaron revisión 8 con los mismos 58 ID y una sola alta. Hoy y la agenda devolvieron las seis recomendaciones de D10 y se conservó el tren. Sin reenvío del cambio.

**R1-03 en el dispositivo.** Se descargó V14. Con la red denegada solo a la beta, se puso en segundo plano, se reabrió y se cambió de D9 a D10. Estaban las tres visitas de la mañana, incluida Gion (202–204). Se restauró la conectividad del paquete. Las confirmaciones tardías y la cancelación se comprobaron en laboratorio.

**S05 en 156.** Tras cerrar V14 se ingresó con V21. El D1 de julio recuperó la descarga previa y se completó otra a las 14:00 (205–206). El UID era exclusivo de la beta. Se volvieron a comprobar los 682 paquetes permitidos antes de habilitar el corte. Sin tráfico para la beta se envió a segundo plano y se reabrió. Se verificaron D1, D7, D8, D14, D15, D18 y D21. Se vieron Sakura QA hasta D7, Kamo QA en D8 y D14, Namba QA en D15 y Ueno QA en D18 y D21. Las capturas 208–213 cubren los límites y el regreso. Para D1 se conserva la comprobación por texto de la interfaz. Se descartó la captura 207 y su mosaico porque se superpuso una notificación externa. Desde 214 se excluye un margen superior mayor. Se comprobó que la denegación seguía activa en D21 y se restauró al salir. Otra sesión confirmó revisión 9, 86 actividades y las mismas huellas por semana.

**S01 y S02 en 156, escala 100 %.** Tras salir de V21, Free no mostró datos privados. En español se tocaron los marcadores de Tokio (214–219) y Kioto (220–225), Osaka y el retorno a Tokio (226–227). En inglés se verificó la misma secuencia en 245–258. Azul con tilde, candado rojo, selección dorada, nombre oculto con pase, flechas 22 → 23 → 22 y cierre. En ambos idiomas, selección de las fichas gratuitas 13/66 y 12/65. Osaka mostró 0 gratuitos y 65 con pase. Se comprobó el retorno a español y la lista de idiomas de la aplicación vacía.

**Arranque en inglés.** Cambiar el idioma de la beta en caliente no bastó. En el primer arranque en frío se reprodujo el encuadre transitorio de Hawái y el aviso de ciudad vacía (228–230). Tokio apareció después (231). Los gestos programados antes de tener el mapa listo terminaron en la pantalla del pase, sin iniciar compras. Se descartó la secuencia como prueba de pines. La repetición esperó los recuentos de la ciudad y comprobó el tipo de cada ficha antes de continuar. Queda por distinguir una respuesta temporalmente vacía del estado de inicialización. No se asigna causa a la API sin una traza.

**S02 y S06 en 156.** Tras restaurar el idioma, se cortó la red solo a la beta. Doble toque en Cambiar PIN, Atrás y reapertura devolvieron el acceso sin revelar datos privados. Se restableció el tráfico y se realizaron otras cuatro entradas Free con salida por PIN, con doble toque en la tercera y quinta. Los cinco ciclos terminaron en el acceso con el mismo proceso. Se ingresó con V7 y no aparecieron datos de V14 ni V21.

**S03 y S08 en 156.** Se identificaron en el teléfono el hotel renombrado, la visita y la única idea de D1 y la cena de D3 a las 19:00. El detalle de la cena muestra el nombre personal y el estado de dirección no disponible (259–263). Se generó una propuesta de 7 días con 27 ideas, se reemplazó la primera, se descartó la propuesta y se volvió a la agenda. No se aplicó una segunda idea al V7 que ya tenía una (264–271). Las sesiones HTTPS anterior y posterior acreditaron revisión 6, los mismos tres ID y la dirección del hotel. Con una nueva copia, sesión vigente y tráfico del paquete denegado se recuperaron D1 y D3 tras reanudar (272–274). Se restableció el acceso a la red, se cerró sesión y se dejó la pantalla de acceso en español.

**Dos límites observados.** El reemplazo de Ueno QA por Ueno Galería QA 19 volvió a dejar en la siguiente idea una explicación que citaba Ueno QA (266–267). Conviene revisar cómo se recalcula esa referencia al sustituir paradas. Los datos no acreditan un cambio del ID de la segunda parada. En la muestra de objetivos táctiles se contrastaron los rectángulos nativos con 180 píxeles para 48 dp a densidad 600. En el detalle de la cena los 10 controles habilitados y en la parte inferior del planificador los 9 habilitados alcanzaron el umbral en la muestra. Antes de desplazar la lista hubo rectángulos recortados por el borde de la ventana. No se computan como medidas de controles completos. Falta cobertura del resto de pantallas.

### FIN-01 · Reinstalaciones autorizadas de la beta 156

Se conservó una copia del APK firmado. En cada ciclo se verificaron paquete, versión, firma y huella antes de quitar exclusivamente la beta. Se confirmó la ausencia del paquete, se instaló sin la opción de actualización, se limpiaron los datos del paquete recién instalado para excluir restauraciones automáticas y se verificó la fecha de primera instalación y la huella de `base.apk`. Sin túneles, sin cambiar escala, orientación o idioma del sistema. En el arranque se exigió acceso anónimo y formulario inicial sin datos de otro viaje antes de usar el PIN correspondiente.

```text
adb uninstall com.yuku.travelcompanion.beta
adb shell pm path com.yuku.travelcompanion.beta
adb install artifacts/beta06/physical/m11-00/r1/TravelCompanion-beta-156.apk
adb shell pm clear --user 0 com.yuku.travelcompanion.beta
adb shell pm path com.yuku.travelcompanion.beta
adb shell sha256sum <ruta de base.apk obtenida en la última consulta>
```

**Alcance de los datos.** La reinstalación sí elimina la copia local. Conserva los viajes sintéticos en Render que se crearon desde cero en la ronda de 155. [InternalBetaAccounts](../../src/TravelCompanion.Api/Data/InternalBetaAccounts.cs#L12) define cuatro alias y conserva los ya creados. La nueva ronda prueba la recuperación remota en instalaciones independientes. No se repitió la creación completa sobre cuentas en blanco, no se reinició la base, no se rotaron PIN y no se eliminaron viajes.

**V7 · 14:22:57.** Desde Crear mi viaje se revisó el formulario vacío y se canceló. Tokio mostró 2 gratuitos y 64 con pase. Se tocaron el azul 13/66 y el restringido 22/66. Al cambiar a PIN aparecieron la dirección guardada en la API, el hotel renombrado y las tres actividades esperadas. Se comprobó que no había descarga al entrar y se obtuvo una nueva. Con la red deshabilitada solo para la beta y tras reanudar, se verificaron la visita y la idea de D1, la cena de D3 a las 19:00 y la base de D7. En una segunda sesión se confirmaron revisión 6 y los mismos tres ID. Capturas 275–281, registro `r1/clean-V7.txt`.

**V14 · 14:25:42.** Se repitió el acceso desde Free. En Kioto se comprobaron las fichas 12/65 y 22/65 antes de ingresar con el PIN de V14. Se visitaron D1, D5, D7, D8 y D10, con el hotel de llegada en D5 y D10. D10 conservaba las tres visitas de la mañana, incluida Gion. Capturas 282–298, registro `r1/clean-V14.txt`.

Se editaron ambas llegadas y se restauraron sus valores de partida desde el editor del teléfono. Cada fila se verificó con una sesión HTTPS independiente. Los cuatro guardados conservaron los 59 ID. Se cotejaron huellas de los objetos de agenda por semana ordenados por ID.

| Revisión confirmada | D5, Tokio a Kioto | D10, Kioto a Osaka | Coincidencia con los datos iniciales |
|---|---|---|---|
| 8 | 09:00–11:15 | 15:00–15:40 | Referencia con 28 y 31 actividades |
| 9 | 09:00–11:10 | 15:00–15:40 | Segunda semana intacta |
| 10 | 09:00–11:15 | 15:00–15:40 | Ambas semanas iguales |
| 11 | 09:00–11:15 | 15:00–15:45 | Primera semana intacta |
| 12 | 09:00–11:15 | 15:00–15:40 | Ambas semanas iguales |

La descarga no estaba disponible al entrar. Se generó una copia desde el APK 156. Al volver del segundo plano con la red de la beta denegada se verificaron Gion, el tren con llegada a las 15:40 y la base de D14. Se comprobó el corte hasta D14 y la restitución de la red. Capturas 299–306.

**V21 · 14:31:09.** Desde Free se verificó Osaka con cero gratuitos y 65 lugares con pase. Se volvió a Tokio y se ingresó con el PIN de V21. La app no contaba con una descarga al entrar. La primera descarga terminó correctamente y se interrumpió la siguiente al salir de la pestaña. La interfaz indicó que conservaba la última copia disponible. Con el acceso de red denegado solo a la beta se envió a segundo plano y se reabrió. Se comprobaron los días indicados, incluidos los que todavía no se habían visitado en esta instalación.

| Día de julio de 2027 | Base observada sin API | Capturas |
|---|---|---|
| 1 y 7 | Sakura QA | 311–312 |
| 8 y 14 | Kamo QA | 313–314 |
| 15 | Namba QA | 315 |
| 18 y 21 | Ueno QA | 316–317 |

El corte siguió activo hasta D21. Se restauró la conectividad y se comprobó el estado de la API. Una nueva sesión verificó revisión 9, las cuatro direcciones, los 86 ID sin cambios y la misma huella de cada semana. El backend seguía en `9b4849b`, ambas comprobaciones HTTPS dieron 200 y la base estaba disponible. Capturas 307–317 y registro `r1/clean-V21.txt`.

**S05 e INT-04 · Edición y recuperación en la instalación limpia de V21.** En el primer intento de navegar a D20 se pulsó por coordenadas el D21 ya seleccionado. El [control de días](../../src/TravelCompanion.Mobile/Pages/SchedulePage.xaml.cs#L275) ejecuta en ese caso el [mapa de la estancia](../../src/TravelCompanion.Mobile/ViewModels/ScheduleViewModel.cs#L283). Al perder el foco se detuvieron las acciones. No se detectó una excepción fatal de la beta. Para el ensayo válido se usó la etiqueta 20/7, que en esa posición no coincidía con el centro de la pantalla.

| Paso en el Samsung | Comprobación HTTPS independiente | Evidencia |
|---|---|---|
| Abrir Cena fija V21 de D20 | Revisión 9, una cena a las 19:00, 86 actividades | 318–319 |
| Denegar el tráfico a la beta y guardar 19:30 | Con la denegación aún activa, la API conservaba revisión 9 y 19:00. El editor mantuvo 19:30 y mostró error de conexión. | 320–321 |
| Reconectar y pulsar Guardar una vez | Revisión 10, una cena a las 19:30 y los 86 ID originales. Semanas 1 y 2 sin cambios. | 322–324 |
| Restituir las 19:00 con un segundo guardado deliberado | Revisión 11, una cena, mismos 86 ID y las tres huellas de semana iguales a las de revisión 9. | 325–326 |
| Reintentar la descarga interrumpida y volver a desconectar el paquete | Descarga completa. Tras reanudar, D20 mostraba las 19:00 desde la copia actualizada. Al finalizar se verificó la restauración de la red. | 327–328 |

El reintento requirió una pulsación de la persona usuaria. En la primera comprobación tras pulsarla, el botón de guardado seguía deshabilitado y se veía el indicador de progreso. Se esperó a que reapareciera la agenda sin repetir la operación. La observación confirma un cambio efectivo por guardado y ausencia de duplicados. No se infiere un conteo de solicitudes de red a partir de las revisiones.

### S08 · Fichas en ES y EN en el APK 156

Se volvió a entrar por PIN con V7 después de cerrar V21. En inglés se conservaron el nombre personal de la cena y las 19:00. El tipo se mostró como «Event» y el aviso como «Address not available» tanto en el espacio del mapa como en la ficha. En español se vio «Evento» y «Dirección no disponible». Para Ueno Galería QA 09 se verificaron mapa con cartografía, título, dirección del catálogo y rótulo de recomendación en ambos idiomas. Las notas del catálogo no se traducen. Se verificaron Atrás y el regreso al itinerario. Evidencia 262, 329–334. Los dos casos de [ScheduleItemDetailTests](../../tests/TravelCompanion.Mobile.Tests/ScheduleItemDetailTests.cs#L12) pasaron dentro de las 1.047 pruebas de lógica.

**Límite táctil de UX-02.** En el Samsung, 48 dp equivalen a 180 píxeles a densidad 600. En el detalle sin dirección los 10 objetivos habilitados medidos en EN y ES alcanzaron el umbral. Con dirección, los cuatro [botones de acciones](../../src/TravelCompanion.Mobile/Pages/ScheduleItemDetailPage.xaml#L147) estuvieron parcialmente recortados al principio. Tras desplazar la ficha se midieron completamente en español y superaron o igualaron el mínimo. El zoom nativo quedó por debajo del umbral. Ver R2 para la reproducción y corrección. La caja del marcador del SDK en la ficha midió 109 × 150 px. El muestreo posterior del área efectiva está en R2-06. TalkBack sin ejecutar.

Se restauró el idioma de la beta a la lista original vacía y se comprobó el inicio en español. Al finalizar la última consulta de V7 se cerró sesión. Se verificó la red permitida, cadena de prueba desactivada, ausencia de túneles, ubicación denegada y configuración original de pantalla.

### S06 · Aislamiento en la API remota después de la prueba física

Se abrieron cuatro sesiones de prueba por HTTPS en la misma ronda con instancias de cliente independientes. Las cuatro devolvieron modo Builder, edición autorizada, cuatro titulares y cuatro viajes distintos. Se compararon el ID de viaje, la revisión y los ID de cada actividad antes y después de cerrar Control. No se guardaron credenciales ni se enviaron cambios de actividad.

| Sesión | Revisión y actividades iniciales | GET de agenda tras cerrar Control |
|---|---|---|
| Control | 3 y 2 | HTTP 401 en ambos intentos. Cada POST de cierre devolvió 204. |
| V7 | 6 y 3 | HTTP 200, misma revisión y mismos ID. |
| V14 | 8 y 59 | HTTP 200, misma revisión y mismos ID. |
| V21 | 9 y 86 | HTTP 200, misma revisión y mismos ID. |

Secuencia por `HttpClient` sin redirecciones ni cookies. Se enviaron `POST /api/auth/pin-login` y `GET /api/me/schedule` para cada alias. Para Control se repitió dos veces `POST /api/auth/logout` seguido de la lectura con la sesión cerrada. Se releyeron las tres agendas restantes y se cerraron las tres sesiones con HTTP 204.

**Límite.** Este ensayo confirma la invalidación de una sesión y que otra cuenta conserva su agenda. La [política de acceso](../../src/TravelCompanion.Api/Services/AccessGrantPolicy.cs#L30) distingue el estado de la suscripción del cierre de sesión. Para probar en pantalla el permiso revocado o vencido, la edición restringida y el cambio entre dos viajes del mismo titular hacen falta datos preparados para esos casos. No se alteró la vigencia de los cuatro accesos. La respuesta tardía al cambiar de contexto se cubrió en las pruebas de DayPlannerViewModelTests, sin inyección de retardos en Render.

### Dos observaciones para seguimiento

- **Explicación anterior tras reemplazar una parada.** La [API elige la referencia por una parada adyacente](../../src/TravelCompanion.Api/Services/TravelChatService.DayPlanning.cs#L426), [sustituye solo el elemento pedido](../../src/TravelCompanion.Api/Services/DayPlanService.cs#L195) y [el cliente actualiza solo esa fila](../../src/TravelCompanion.Mobile/ViewModels/DayPlannerViewModel.Replacement.cs#L79). La [prueba de contrato](../../tests/TravelCompanion.Api.Tests/DayPlanReplacementTests.cs#L44) exige que todas las demás paradas se serialicen de forma idéntica. La explicación puede quedar referida a la visita eliminada. Revisar por separado si la referencia sigue vigente al sustituir la idea vecina. Para corregirlo, preservar IDs, horarios y selección y permitir recalcular solo las justificaciones afectadas en ambos idiomas. No se modificó el backend durante M11-00.
- **Primera carga del mapa.** [LoadInitialAsync](../../src/TravelCompanion.Mobile/ViewModels/FreeMapViewModel.cs#L296) filtra la respuesta de ciudades y genera el aviso cuando no quedan ciudades utilizables. Para reproducir con diagnóstico, registrar solo estado HTTP, cantidad de ciudades utilizables, idioma y momento de la primera lista válida en laboratorio. Comprobar que el mensaje de reintento aparece ante un vacío real y que durante la carga no se presenta un destino ajeno al catálogo.

## R2 · Zoom en los mapas de Android

**Reproducción en 156.** En la ficha con dirección los botones nativos de ampliar y reducir ocupaban 158 × 148 y 158 × 152 px, frente a los 180 × 180 px exigidos a densidad 600. El árbol por sí solo no demostraba el tamaño efectivo. Se comprobó tocando a ambos lados de los límites, en x = 1235 y 1405, a la altura central de cada botón (y = 524 y 674). Ambos extremos distan 170 px entre sí. En las capturas 335–342, el recorte de cartografía de 1115 × 289 px se mantuvo idéntico según el umbral de cambio de más de 14 niveles en algún canal RGB. Al tocar en el centro, x = 1320, cambiaron 230 958 de 322 235 píxeles en cada operación. Esto confirmó el problema en el eje horizontal. El ensayo no mide tiempos de renderizado.

**Cambio.** [MapZoomControls](../../src/TravelCompanion.Mobile/Platforms/Android/MapZoomControls.cs) desactiva los dos botones de Google y usa dos botones de 48 dp con nombre localizado, conservando el mapa, gestos y marcadores nativos. Se asocia al mapa disponible y se desvincula de la cámara al cambiar el controlador. Se integró en [Free](../../src/TravelCompanion.Mobile/Pages/FreeMapPage.xaml.cs), [Mapa](../../src/TravelCompanion.Mobile/Pages/MapPage.xaml.cs), [detalle de actividad](../../src/TravelCompanion.Mobile/Pages/ScheduleItemDetailPage.xaml.cs) y [detalle de recomendación](../../src/TravelCompanion.Mobile/Pages/RecommendationDetailPage.xaml.cs). Se conserva el comportamiento de otras plataformas. Las dos pruebas de recursos ES/EN en [FreeMapViewModelTests](../../tests/TravelCompanion.Mobile.Tests/FreeMapViewModelTests.cs#L12) fallaron antes del cambio. Después pasaron las 154 pruebas enfocadas de mapas, detalle, planificador y sincronización. El tamaño efectivo se validó aparte en el teléfono.

**Candidato intermedio 157.** Se comprobó la firma, se reinstaló desde cero y se abrieron fichas gratuitas y con pase en Tokio y Kioto (343–350). Los controles sí medían 180 × 180 px, pero la tarjeta inicial del mapa Free los tapaba sin selección (348). Se descartó este APK. La corrección en 158 desplaza solo los controles por encima del resumen y usa el espacio ya reservado al seleccionar un pin. Se mantiene la cámara del mapa sin selección.

| Evidencia local, bajo `artifacts/beta06/physical/m11-00/` | SHA-256 |
|---|---|
| `r2/TravelCompanion-beta-157.apk` | `F2093E806C1348C4A6C019051E70A33733004D5B7B46AA7526836CBC74962F5F` |
| `r2/mobile-157.patch` | `35D57B2964553CECE4FB04AD4400B2E9D04C17909F886C3082465E3357116C27` |
| `r2/candidate-after.sha256` | `C755F41715D0E5C69AC3B74AC0DA9B3BDE3E8753999A1E618E0B56583114204C` |
| `r2b/mobile-158.patch`, incluye las dos correcciones y las pruebas | `0ED5BB99E529A230C1501D4CC3A3B462B46F266567EE7639E10B0AEBD4D26154` |
| `r2b/candidate-after.sha256`, 383 entradas | `0462E3BAAB53CAAE04A2C40144FF8AF01BF3FC54AD9FB7C6826AD9848E33FD22` |
| `r2b/TravelCompanion-beta-158.apk` | `C5185549217D085CF77397EB909CDAE08E7DE5A369F0CB094D720482BCAE682F` |

Se ejecutaron los comandos de R1 con los directorios y versiones de la tabla. Para la restauración de 158 se pasó además `-p:Configuration=Release`. El primer build falló con NETSDK1005 porque la restauración para Android dejó Shared sin el destino net10.0. Tras restaurar Shared por separado se repitió la compilación Release en el mismo directorio aislado. Resultado de 158, 0 errores y 210 advertencias XC0025. Mobile 1049/1049 y Shared 122/122, sin omisiones, registrados en `r2b/mobile-final.trx` y `r2b/shared-final.trx`. Los manifiestos de entrada y salida coinciden. El grafo resuelto coincide con R1. Se verificaron paquete, versión y continuidad de firma mediante aapt y apksigner. El manifiesto de fuentes y el parche identifican el código local sobre el SHA base. Se conservan ambos APK.

### Samsung · APK 158

La reinstalación de las 15:31:56 recuperó el inicio limpio. En ES 100 % el mapa mostró la ficha azul 13/66 y el candado 22/66 en Tokio. Se verificaron 22 → 23 → 22 y cierre. En Kioto se probaron 12/65 y 22/65. Tras cerrar la ficha los botones quedaron por encima del resumen (351–360). En x = 1236 y 1404, a seis píxeles de los dos bordes, se alternó ampliar y reducir. En el área de mapa de 1115 × 530 px, el control en reposo quedó sin cambios y cada uno de los cuatro toques modificó 388 321 píxeles con el umbral anterior (361–364). En EN 100 % se repitieron los dos tipos de pin y las flechas en ambas ciudades y la navegación a Osaka y vuelta a Tokio (367–380). Idioma de la app restaurado.

**Incidencia del estado de error.** La primera apertura de Free en inglés presentó cartografía de Hawái, el aviso de carga fallida y los controles parcialmente ocultos detrás de Retry (366). Al regresar al español se observó el mismo error. Reintentar recuperó Tokio (390). No se atribuye una causa al fallo de carga. Para 159, [FreeMapPage](../../src/TravelCompanion.Mobile/Pages/FreeMapPage.xaml.cs#L55) vincula la visibilidad del contenedor de mapa en Android a la disponibilidad de la vista previa de la ciudad. El aviso y el reintento quedan fuera de ese contenedor.

### Samsung · APK 159

**Candidato 159.** Instalación limpia a las 15:38:00. Se validó la firma, el código, el paquete y la igualdad exacta del APK instalado con la copia local. En `r2c`, bajo el mismo directorio de evidencia, se usaron los mismos comandos de Release que para 158, con el directorio y `ApplicationVersion` actualizados. La compilación terminó con 0 errores y 210 advertencias XC0025. Los TRX `mobile-final` y `shared-final` registran 1049/1049 y 122/122 pruebas aprobadas, sin omisiones. Los manifiestos de entrada y salida coinciden en los 383 archivos y el inventario de paquetes sigue idéntico al de 156. El parche incluye el nuevo archivo de controles, aún sin seguimiento en Git.

| Archivo en `r2c/` | SHA-256 |
|---|---|
| `TravelCompanion-beta-159.apk` | `6D68CE3873B94659F87E7D00CA8C9DBAF2DD6DA25818FEC91AD1687B8063FD6C` |
| `mobile-159.patch` | `C412065058A0B4BD140A1C72601E69E05A674B0A1E4204BE075A4F57D71B178A` |
| `candidate-after.sha256` | `FCFCDAD32E2B2A55DED79B9199578C172127F5B0F99624D129E529FEB76AA7CC` |

**Free, ES 100 %.** Inicio con formulario vacío, sin conceder ubicación. Tokio 2/64 y Kioto 2/63 (libres/con pase). Selección directa del azul con tilde y del rojo con candado en ambas ciudades, selección dorada y ficha correspondiente. La ficha de pago ocultó los datos de catálogo. En Tokio funcionaron las flechas 22 → 23 → 22 y el cierre. En Kioto, después de cerrar la ficha, los botones de 180 × 180 px se mantuvieron sobre el resumen, sin duplicados. En las capturas 400–405 el control en reposo cambió 0 píxeles de 590 950 y los cuatro toques a 6 px de los bordes cambiaron respectivamente 388 319, 388 319, 388 319 y 388 322. Evidencia 392–405.

**Error y recuperación.** Se comprobó que la cadena de prueba estuviera desactivada, los 682 paquetes consultados con acceso permitido y el UID de la beta sin compartir. Se impidió temporalmente el tráfico solo de la beta. Al abrir Osaka sin vista previa, se mostró el aviso con Reintentar, sin mapa predeterminado ni botones de zoom en el árbol (406). Tras restaurar el acceso, un toque en Reintentar cargó Osaka con 0/65 y los dos controles de zoom. Volver a Tokio recuperó 2/64 (407–408). Se verificó la restauración de la red. Esta prueba valida la presentación y recuperación del error inducido. La causa del anterior fallo espontáneo no está determinada.

**Free, EN 100 %.** Tras cambiar el idioma de la beta se reprodujo el aviso «No cities are available on the map yet» (409). No se mostró Hawái ni el zoom. Retry recuperó Tokio. Se confirmaron ambos tipos de marcador en Tokio y Kioto, las fichas 13/66 y 12/65, el candado 22, la secuencia 22 → 23 → 22 y el cierre. Osaka mostró 0/65 y al volver a Tokio se recuperó 2/64 (411–424). Se midieron dos botones de 180 × 180 px, Zoom in y Zoom out, sin duplicados. Se restauró el idioma del paquete a la lista original vacía. [El cliente](../../src/TravelCompanion.Mobile/Services/TravelCompanionApiClient.cs#L246) puede devolver nulo ante un estado HTTP no exitoso y [el almacén](../../src/TravelCompanion.Mobile/Services/FreeMapStore.cs#L103) también descarta respuestas de otro contexto. El aviso por sí solo no prueba que falten ciudades en Render. El diagnóstico de la carga intermitente queda abierto.

**V7 con PIN.** La cuenta recuperó su visita y la recomendación de Ueno en el día 1 (425). En la ficha se midieron dos controles de 180 × 180 px (x = 1227–1407, y = 401–581 y 596–776). Con el mismo recorte que en 156, la referencia estática dio 0 y los cuatro toques dieron 241 576, 241 576, 241 573 y 241 573 píxeles cambiados (426–431). Atrás devolvió a Viaje. En D3 la ficha de la cena sin dirección mostró el aviso y no expuso ningún control de zoom (432).

**A01 en 159.** Los dos controles de salud HTTPS respondieron 200. La sesión independiente de V7 confirmó revisión 6, tres actividades y la cena de D3 a las 19:00. Se agregó el sufijo temporal « QA» al título desde el editor y se pulsó Guardar cambios una vez. Otra sesión confirmó revisión 7, los mismos tres ID y una sola cena con el título editado (434–435). Tras cerrar sesión, se repitió el acceso por PIN en inglés. La recomendación conservó la dirección y sus dos controles de 180 × 180 px en inglés. En D3 se leyó el nuevo nombre (433 y 436). Se cerró sesión, se restauró el idioma y se reingresó en español. Se retiró el sufijo con un guardado deliberado (437–438). La consulta independiente confirmó revisión 8, nombre y hora originales, la misma visita y la misma recomendación. La huella de los ID permaneció igual en las tres revisiones.

**Mapa del viaje y ficha de propuesta.** En el mapa con PIN se midieron dos botones de 180 × 180 px antes y después de abrir la segunda recomendación, Marunouchi Ramen QA 04 (439–446). Se verificó el encuadre del marcador seleccionado. En el recorte de 1115 × 810 px, sin toques cambiaron 0 píxeles. En los cuatro toques cambiaron 525 830, 525 830, 525 829 y 525 829. Desde Planificar en D3 se generó una propuesta de catálogo de un día y se abrió la información de Ueno QA. El mapa de la ficha tenía dos botones de 180 × 180 px. En el recorte de 1115 × 289 px se midieron 0 píxeles cambiados en reposo y 247 708, 247 708, 247 707 y 247 707 con los cuatro toques (448–457). Atrás devolvió a las tres ideas. Se salió sin aplicarlas. La API confirmó revisión 8 y tres actividades, con los mismos ID. Los resultados cierran R2-01 a R2-05 para la configuración probada.

**V14 en 159.** Reinstalación limpia a las 15:49:21, entrada directa por PIN. Agenda de D1 con Sakura QA, D5 con llegada del tren a las 11:15 y Kamo QA, D7 y D8 en Kioto, D10 y D14 con Namba QA. D10 mostró Kawaramachi Galería QA 09 y Gion Galería QA 27 en la mañana (459–464). Otra sesión confirmó revisión 12, 59 actividades, 28 y 31 por semana, ambos trenes y las tres direcciones. Se repitió la recuperación de la agenda. La verificación cronometrada de aplicar desde D8 corresponde a 156.

**V21 en 159.** Reinstalación limpia a las 15:50:42. Desde el PIN se verificaron Sakura QA en D1, D3 y D7, Kamo QA en D8 y D14, Namba QA en D15 y Ueno QA en D18, D20 y D21. Se vio una cena fija a las 19:00 en D20 (466–475). Lectura independiente, revisión 11, 86 actividades repartidas en 28, 29 y 29, cuatro direcciones y una sola cena de D20. El ensayo de interrupción, reanudación y escritura sin red se conserva como evidencia de 156. Los registros de instalación de 159 quedaron en `r2c/clean-V7.txt`, `r2c/clean-V14.txt` y `r2c/clean-V21.txt`.

### MED-01 y MED-02 · Muestra física parcial en 159

Se alternaron D3 y D4 diez veces en cada viaje, comprobando la fecha seleccionada en cada paso y el mismo proceso al terminar. Se esperaron 2,5 s adicionales antes de leer `adb shell dumpsys meminfo com.yuku.travelcompanion.beta` al inicio y tras 5 y 10 cambios. Archivos locales `r2c/memory-v7.csv` y `r2c/memory-v21.csv`. Cada fila es una serie de un solo recorrido. En V7 se había abierto el mapa antes del ensayo. En V21 se empezó desde Viaje. Se conserva esa diferencia para evitar una comparación engañosa.

| Viaje | PSS en kB, inicio / 5 / 10 | RSS en kB, inicio / 5 / 10 | Vistas Android | Actividades Android |
|---|---|---|---|---|
| V7 | 640449 / 563211 / 571582 | 764708 / 687468 / 695868 | 660 / 847 / 877 | 1 / 1 / 1 |
| V21 | 359951 / 334282 / 353999 | 476308 / 417012 / 437256 | 593 / 649 / 945 | 1 / 1 / 1 |

Aumentó la cantidad de vistas en ambos ensayos, pero el PSS y el RSS finales quedaron por debajo del inicio. Contar vistas nativas no permite determinar cuántas páginas MAUI quedaron retenidas. Falta comparar cinco repeticiones por escenario con el mismo estado previo, tomar trazas de asignaciones y de referencias a las páginas y comprobar si la cantidad se estabiliza tras el reposo. Mantener separadas las mediciones de laboratorio y las remotas. Estas muestras no certifican tiempos de carga, solicitudes ni bytes y no permiten afirmar una fuga.

### R2-06 · Barra de navegación del SDK y APK 160

Al reabrir V21 en 159 se probó el marcador de la primera ficha de D1. La caja de 109 × 150 px no representa toda el área activa. Al tocar a 84 y 89 px del centro (721, 405) en los cuatro sentidos, apareció la barra de Google en los ocho ensayos. La barra se ocultó entre toques. Este muestreo confirma una superficie efectiva mayor que la caja declarada. No certifica el cuadrado completo de 180 × 180 px ni otros marcadores. Las acciones «Cómo llegar» y «Abrir en Google Maps» quedaban solapadas por el botón de reducir. El intervalo de la segunda acción era x = 1247–1399, y = 592–750. El botón de reducir ocupaba x = 1227–1407, y = 596–776 (476–477).

La única diferencia en fuentes de 159 a 160 está en [MapZoomControls](../../src/TravelCompanion.Mobile/Platforms/Android/MapZoomControls.cs). Se deshabilitó la barra automática de Google, manteniendo el acceso explícito a Maps en [Free](../../src/TravelCompanion.Mobile/Pages/FreeMapPage.xaml#L196), [Mapa](../../src/TravelCompanion.Mobile/Pages/MapPage.xaml#L294), [actividad](../../src/TravelCompanion.Mobile/Pages/ScheduleItemDetailPage.xaml#L147) y [recomendación](../../src/TravelCompanion.Mobile/Pages/RecommendationDetailPage.xaml#L116). Se conservan las condiciones de visibilidad y acceso de cada pantalla.

**APK 160.** Proceso de compilación de R2 en el directorio aislado `r2d`, con `ApplicationVersion=160`. Compiló con 0 errores y 210 advertencias XC0025. Mobile 1049/1049 y Shared 122/122 en Release, sin omisiones. Firma coherente con los candidatos anteriores. Reinstalación limpia de la beta a las 15:56:33, paquete y SHA-256 cotejados con el archivo local. Misma API de beta por HTTPS, sin túneles.

| Archivo en `r2d/` | SHA-256 |
|---|---|
| `TravelCompanion-beta-160.apk` | `E514237E27E7B84E9C614CE0288F038F7A4882AE8D8413AB5DC50A7651E0BC80` |
| `mobile-160.patch` | `F78F092B7B702A4DA81864FF451D93DECEE6B9B0971610819DA124F5502F1DF9` |
| `candidate-after.sha256`, 383 entradas | `DEC28AED3A22DB7799FF3A8D4B355688D8F744DC9B878D6F01E510C3D5D33B7E` |
| `resolved-packages.txt` | `1A1993974DCD9B3F8A87D760A391FD94B100BD70F03790D9840E9952B0B0A243` |

**Resultado R2-06.** En Free se volvió a probar inicio limpio, Tokio, Kioto y ambos tipos de marcador. El pin azul expuso la acción de la app para abrir Maps, el restringido la ocultó y mantuvo la ficha sin nombre (478–482). En V7 se abrió la ficha de Ueno Galería QA 09 y se tocó el marcador en (637, 405). El árbol ya no mostró las acciones automáticas detrás del zoom. Se mantuvo habilitado el botón propio para Maps y se comprobó su visibilidad al desplazar la ficha (483–491). En el recorte de 1115 × 289 px el control en reposo cambió 0 píxeles y los cuatro toques cerca de los bordes cambiaron 229 148 cada uno (485–490).

En el mapa con PIN se seleccionó Marunouchi Ramen QA 04 y se comprobaron dos controles de zoom y la acción para abrir Maps (492). La agenda mantuvo una cena de D3 a las 19:00 (493). Desde el planificador se generaron tres ideas y se abrió Ueno Galería QA 27. Tras tocar el marcador se conservaron el zoom y el botón Ver en el mapa sin barra superpuesta (494b–497). Se volvió a la propuesta y se salió sin añadir las ideas (498). Los cuatro mapas midieron 180 × 180 px por botón. Se verificó la disponibilidad de las acciones sin abrir Google Maps ni enviarle una dirección. Alcance exclusivo de R2-06 en Android.

**A01 en 160.** Salud y disponibilidad por HTTPS 200, base OK. Se repitió la edición de la cena de D3 sobre revisión 8. La primera comprobación visual tras guardar no llegó a la sección Reservas (500). Al desplazar la agenda se comprobó el título con el sufijo temporal, sin repetir el envío (499, 500b). Otra sesión confirmó revisión 9, tres actividades y una sola cena. Tras cerrar y volver a entrar por PIN en inglés se verificaron los botones Zoom in y Zoom out en la recomendación y se leyó la cena editada (501–502). Se cerró sesión, se restauró el idioma y se reingresó en español. Al retirar el sufijo y guardar (503–504), la lectura independiente confirmó revisión 10, los tres ID originales, la dirección del hotel y la cena con el título original a las 19:00. Cada edición se guardó deliberadamente una sola vez. No se crearon actividades.

**S06 en 160.** Después de V7 se inició sesión con V14 y luego V21 en la misma instalación, cerrando cada sesión desde Cuenta y sin borrar datos entre titulares. V14 mostró D1 y D10, con dos de las tres visitas de la mañana de D10 visibles sin desplazamiento y el hotel de Osaka (505–506). V21 mostró sus cuatro bases en D1, D8, D15 y D18, la cena de D20 y el último día en Tokio (507–513). Los días y títulos correspondían a cada viaje y no se observaron datos de V7 en los inicios de V14 y V21. En sesiones independientes se confirmaron revisiones 12 y 11, las mismas 59 y 86 actividades y las mismas huellas por semana. Sin datos nuevos para simular caducidad, revocación del permiso, solo lectura o un cambio entre dos viajes del mismo titular.

**Cobertura exacta de 160.** Reinstalación limpia, Free en español e inglés al 100 %, visitas de control en las cuatro pantallas con mapa, escritura y reingreso de V7 en ES/EN, V14 y V21 por PIN, aislamiento, salida de Free y lectura de V21 sin red. La comprobación de la agenda inmediatamente después de aplicar ideas corresponde a 156. Repetir el conjunto sobre el candidato que se vaya a aprobar cuando se disponga de los datos y condiciones pendientes. No se transfieren resultados nativos entre APK.

### S06 · Prueba de cambios de acceso sobre la copia reconstruida de 160

**12/12 casos de API aprobados en Release, sin omisiones.** La API conserva el SHA base. Se empleó servidor HTTP de pruebas con [almacenamiento EF en memoria](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.cs#L412) y datos sintéticos. Se verificaron los doce nombres y resultados en el TRX. Se conservó su resumen con filtro y huella en `r2d/s06-access.txt`, SHA-256 `F5905859100780EEFC6EB7D83ED27EFB140DBB23994297DB512AD48F0CBA46B4`. La copia de ejecución temporal se eliminó. No sumar estas repeticiones a los totales de CI.

| Evidencia | Resultado verificado |
|---|---|
| [Cuatro variantes del flujo beta](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.BetaIntegrity.cs#L209) | Una sesión vencida obtuvo 401 al confirmar. Pase vencido, revocado y solo lectura obtuvieron 403. No se creó reserva ni recibo de aplicación y no avanzó la revisión. El otro titular conservó el viaje y no pudo seleccionar ni aplicar en el ajeno. |
| [Cuatro variantes de un titular con dos viajes](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.MixedAccess.cs#L18) | Solo el viaje seleccionado determina catálogo y escritura. Se verificaron edición, lectura, vencimiento y revocación del borrador de demostración. |
| [Dos variantes de pérdida del pase](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.MixedAccess.cs#L66) | La sesión abierta pasó a BuilderReadOnly tras revocación o vencimiento. Guardar devolvió 403 y no se insertaron reservas del viaje. |
| [Reingreso a otro viaje](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.MixedAccess.cs#L88) | Una prueba de edición posterior en otro viaje del titular no rehabilitó el borrador anterior. |
| [Vencimiento de la demo Free](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.cs#L132) | El primer guardado inició la ventana de media hora. Se adelantó el vencimiento del registro de laboratorio y un segundo guardado obtuvo 402 y estado ReadOnly. Es una simulación del vencimiento. |

```powershell
$proj = 'tests/TravelCompanion.Api.Tests/TravelCompanion.Api.Tests.csproj'
$filter = 'FullyQualifiedName~FreeBuilderTrialTests.Beta_account_switch_and_access_loss_block_writes_and_proposal_confirmation|FullyQualifiedName~FreeBuilderTrialTests.Mixed_account_|FullyQualifiedName~FreeBuilderTrialTests.First_setup_save_starts_timer_and_expired_editing_requires_upgrade'
dotnet restore $proj --source "$HOME/.nuget/packages" -p:NuGetAudit=false --disable-build-servers --verbosity minimal
dotnet test $proj --no-restore -c Release --filter $filter --logger 'trx;LogFileName=access.trx' --results-directory results --disable-build-servers --verbosity minimal
```

En `r2d/mobile-final.trx` también se verificaron los casos de [confirmación posterior al cierre](../../tests/TravelCompanion.Mobile.Tests/DayPlannerViewModelTests.cs#L193), [cambio de contexto durante la recarga del mapa](../../tests/TravelCompanion.Mobile.Tests/FreeMapViewModelTests.cs#L183), [reingreso del mismo titular](../../tests/TravelCompanion.Mobile.Tests/FreeMapStoreTests.cs#L162), [selección de viaje](../../tests/TravelCompanion.Mobile.Tests/AccountViewModelContextTests.cs#L55) y [restricción por vencimiento ya conocido](../../tests/TravelCompanion.Mobile.Tests/AuthSessionAtomicTests.cs#L257). Forman parte de las 1049 pruebas móviles.

**Límite nativo.** El mapa Free es anónimo. La [demo temporal](../../render.beta.yaml#L37) permite observar solo lectura 30 minutos después de [iniciar la edición](../../src/TravelCompanion.Api/Services/FreeTrialAccessService.cs#L76) en un borrador de prueba independiente. Esto consume esa ventana de edición. La conversión de un [pase activo a solo lectura](../../src/TravelCompanion.Api/Services/UserSessionService.cs#L97) requiere un cambio de permiso con la sesión abierta. El ensayo HTTP no certifica la interfaz ni la caché del teléfono. No se cambiaron los permisos de los viajes remotos ni el reloj del dispositivo.

### Pruebas complementarias del APK 160

**S01 y S02.** Con ubicación denegada y escala al 100 % en inglés se revisaron las fichas gratuitas 13/66 y 12/65 en Tokio y Kioto. En ambas ciudades se tocó también el pin con pase, con candado, nombre oculto y selección dorada. Se ejercitaron las flechas 22 → 23 → 22, cierre, paso a Osaka (0 gratuitos, 65 con pase), retorno a Tokio y salida por Change PIN (516–530). Se midieron dos botones de zoom de 180 × 180 px. Se quitó la preferencia temporal en-US y se verificó la vuelta al español. El primer control en 160 en español está en 478–482.

En español se abrieron cinco sesiones Free y se volvió al inicio mediante Cambiar PIN en el mismo proceso (531–541). La opción de itinerario indicaba 30 minutos. Se probó doble toque en las salidas 1, 3 y 5. Con el tráfico de la beta denegado en la primera, Atrás y reapertura mantuvieron visible el acceso. No reapareció una agenda privada. La oferta de 30 minutos no acredita el vencimiento del plazo. La [lista vacía y el reintento](../../tests/TravelCompanion.Mobile.Tests/FreeMapViewModelTests.cs#L264) se comprobaron en lógica, en ES y EN.

**S05.** En esta instalación V21 aún no estaba disponible sin conexión. Tras descargarlo, con tráfico denegado solo a la beta, se reanudó desde segundo plano. Las bases coincidieron en D1 y D7 (Sakura), D8 y D14 (Kamo), D15 (Namba), D18 y D21 (Ueno). D7 y D14 no se habían visitado en esta instalación. Se comprobó el corte al llegar a cada fecha y la restitución del acceso al finalizar (542–549). Una sesión independiente confirmó revisión 11, 86 actividades, las mismas huellas semanales y la cena D20 a las 19:00. La interrupción durante la descarga y el reintento de escritura se ensayaron en 156.

**S04 y S08.** Tras cerrar V21, V14 abrió D1. D10 mostró Namba QA y, al desplazar la lista, se comprobaron las tres visitas de la mañana de Kioto, Kawaramachi QA 09, Gion QA 27 y Kawaramachi QA 27 (550–552). Lectura independiente con revisión 12, 59 actividades, ambas huellas semanales sin cambios y tren D10 de 15:00 a 15:40. En Calendario del viaje se comprobó la lista, la zona Asia/Tokyo y el desplazamiento con la acción inferior visible (553–554). Sin importar, exportar ni compartir. En la búsqueda se usó el teclado, se verificó la conservación de 130 caracteres, el estado sin coincidencias, el borrado y la búsqueda de Gion con un resultado correcto. Al confirmar reaparecieron los filtros (555–557). Este control de texto largo cubre el campo desplazable. La agenda, las fichas con imágenes y los títulos largos requieren sus propias comprobaciones.

**S07.** En `r2d/mobile-final.trx` pasaron de nuevo [pérdida de respuesta con reinicio](../../tests/TravelCompanion.Mobile.Tests/DayPlannerViewModelTests.cs#L259) y [conflicto o acceso denegado con selección conservada](../../tests/TravelCompanion.Mobile.Tests/DayPlannerViewModelTests.cs#L566). Los ensayos de persistencia del control inicial se distinguen de estas pruebas móviles.

Al devolver el Samsung al titular se verificaron la pantalla de acceso, la red permitida, el idioma original y el SHA-256 de 160. El inventario acumulado hasta 557 contiene 577 PNG. SHA-256 de `r2d/screenshots-final.sha256` `85D89D4E064762DDCC6D9000D36B5E0ADA06FFF884C7D0909E2EAD07F8958FD4`.

## R3 · Borrado de la búsqueda en Android

**Fallo físico en 160.** En V14, Buscar en mi viaje mostró un botón Borrar consulta de 165 × 176 px, de (1155, 389) a (1320, 565). Los toques a derecha e izquierda en x = 1325 y 1152, y los de arriba y abajo en y = 386 y 569, conservaron la búsqueda. Dentro del botón se borró. El ancho entre los límites comprobados era inferior a 180 px, objetivo de 48 dp con densidad 600. El campo también tenía 176 px de alto.

**Cambio.** La [página de búsqueda](../../src/TravelCompanion.Mobile/Pages/TripSearchPage.cs#L35) configura los [controles de Android](../../src/TravelCompanion.Mobile/Platforms/Android/TripSearchTargets.cs) al conectar el controlador. Mantiene el botón y la lógica de AppCompat. El primer ajuste en 161 elevó el ancho a 180 px pero dejó 176 de alto (558–559). Se quitó el espacio vertical que AppCompat reserva dentro de la fila. El cambio está limitado a esa página.

**Resultado de 162.** Se aplicaron los comandos de R1 con configuración Release y códigos 161 y 162. Ambos compilaron con cero errores y 210 advertencias XC0025. Pasaron 16 pruebas enfocadas de búsqueda incluidas en las 1049 de Mobile y 122 de Shared por versión. Se verificaron firma, URL, ausencia de ambos receptores, hash del APK y estado de acceso. Se instaló cada actualización con `adb -d install -r`, conservando los datos de la beta. En 162 se repitió la búsqueda de 130 caracteres en español. Se midió Borrar consulta de (1140, 389) a (1320, 569) y el campo de (270, 389) a (1140, 569). Los toques en (1141, 390) y (1318, 567) borraron consultas distintas. Al confirmar Gion reaparecieron los filtros. Se abrió la única coincidencia de D10 y se volvió a la agenda de D1 (560–566). Se cerró sesión. Al intentar iniciar la repetición en inglés la beta ya no estaba en primer plano, por lo que se detuvieron las interacciones. Idioma de la app sin preferencia explícita. El caso EN de R3 queda pendiente.

| Evidencia local | SHA-256 |
|---|---|
| `r3/TravelCompanion-beta-161.apk` | `B1485738C964753763CE5675213C800208A24D4EC90991CFE5E184DBF836C34E` |
| `r3b/TravelCompanion-beta-162.apk` | `719EAD38D9F3B3F1D6E099C021238B1255A6BB300F620DF15184FF82C032FAA8` |
| `r3b/mobile-162.patch` | `3ADFB9311F12650DFD3A606411DBF72A9700C868997716B7E51BE77864B2394C` |
| `r3b/candidate-after.sha256` | `21422CDC24BC598A4644280EFDBD8827923832E0BA98FE40B48FC30F7EE03037` |
| `r3b/eol-162.json` | `B62B7C0B0938E19F4844767013A35B2637313849CD907BA7FD0D235D18DF7DD8` |

Se reprodujeron los 384 archivos de cada candidato y las cuatro pruebas modificadas con el procedimiento de A05, ajustando directorio, versión, huella de metadatos y recuento. El grafo de paquetes coincidió con 160. Las pruebas físicas anteriores conservan sus propios APK. El perfil posterior de [TestFlight con la API principal](testflight-main.md) no forma parte de estos APK ni acredita M11-00.

<details>
<summary>Prueba de regresión de R3 con el campo de búsqueda activo y texto escrito</summary>

En el Samsung a 600 dpi, en Buscar en mi viaje, comprobar las coordenadas del control de borrar y del campo, sin imprimir el contenido del árbol. Repetir con una consulta distinta y el extremo opuesto. La comprobación no acciona el dispositivo.

```powershell
$raw = (adb -d exec-out uiautomator dump /dev/tty) -join ''
[xml]$tree = $raw.Substring($raw.IndexOf('<?xml'), $raw.LastIndexOf('</hierarchy>') + 12 - $raw.IndexOf('<?xml'))
foreach ($id in 'search_close_btn','search_src_text') {
    $nodes = $tree.SelectNodes("//node[@package='com.yuku.travelcompanion.beta' and @resource-id='com.yuku.travelcompanion.beta:id/$id']")
    if ($nodes.Count -ne 1) { throw "Falta $id" }
    $xy = [regex]::Matches($nodes[0].bounds, '\d+') | ForEach-Object { [int]$_.Value }
    if ($xy[2]-$xy[0] -lt 180 -or $xy[3]-$xy[1] -lt 180) { throw "Objetivo menor a 48 dp en $id" }
}
```

</details>

## A04 · Ficha para la sesión independiente

**Pendiente.** Se necesita una persona ajena al desarrollo, un equipo de prueba con el instalador autorizado y una identidad sintética nueva para V7. Entregar el PIN en privado, sin anotarlo aquí ni en capturas. No reutilizar el V7 ya configurado ni borrar sus datos. El operador registra el equipo, fecha, huella del instalador, servidor y condiciones de red. La persona recibe únicamente las metas.

> Instalá la beta y explorá la parte gratuita. Con tu acceso de prueba prepará siete días en Tokio, elegí las fechas y el hotel, agregá una visita y aceptá una idea sugerida. Después mostrá cómo consultarías tu agenda durante un corte de conexión.

| Tarea observada | Resultado sin guía | Ayuda, abandono o comentario |
|---|---|---|
| Instalar y explorar Free | Pendiente | — |
| Acceder con PIN | Pendiente | — |
| Definir fechas y hotel | Pendiente | — |
| Agregar visita y aceptar una idea | Pendiente | — |
| Encontrar la agenda sin red con la sesión vigente | Pendiente | — |

Si una tarea requiere ayuda, documentar el obstáculo, corregir y repetir. Las pruebas realizadas por desarrollo no acreditan FIN-02.

## A05 · Decisión provisional y condiciones de cierre

### Evidencia de publicación y omisiones

Volví a abrir los tres TRX de la ejecución 50476990186. API 788 aprobadas y una sin ejecutar, Mobile 1.042 aprobadas y Shared 122 aprobadas. La [única omisión](../../tests/TravelCompanion.Api.Tests/YukuTripEndpointTests.cs#L149) requiere una exportación privada de noviembre. Está fuera de la beta sintética y queda sin certificar. El TRX de API sí incluye las cuatro variantes de BetaJourneys, revocación y solo lectura. Las ejecuciones locales que se repiten en CI no se suman.

El archivo local `artifacts/beta06/release-50476990186.zip` tiene SHA-256 `7C46A9233F3399693BD61EC28D3FE50E52B43B9567891909BA51661CE7B382E5`, coincidente con el registrado para [validated-release](https://github.com/JuanBZ92/TravelCompanion/actions/runs/50476990186/artifacts/17305792944). Se cotejaron los bytes de la DLL de API, el manifiesto y el SQL con la extracción. La DLL identifica el SHA de Render. El manifiesto declara la misma revisión, rama `refs/heads/codex/beta-https`, ejecución e intento 1. Se aplicó la [sustitución de Azure por GitHub Actions](beta-github-render.md). Los cambios y APK 156 a 160 siguen siendo locales.

| APK 1.0 | Tamaño en bytes | Origen de la verificación | Instalación |
|---|---:|---|---|
| 155 | 41.680.431 | Fuente base, `after-mobile.sha256`, mismo certificado que 156 | SHA-256 de `base.apk` vuelto a verificar en Samsung arm64-v8a |
| 156 | 41.680.431 | Fuente base + R1, `r1/candidate-after.sha256`. Firma verificada | Instalado por actualización y luego desde cero. SHA-256 de `base.apk` igual al archivo preservado |
| 157 | 41.692.719 | R2, `r2/candidate-after.sha256` | Instalación limpia y huella verificada. Descartado por R2-04. |
| 158 | 41.692.719 | R2, `r2b/candidate-after.sha256` | Instalación limpia y huella verificada. Descartado por R2-05. |
| 159 | 41.692.719 | R2, `r2c/candidate-after.sha256` | Tres instalaciones limpias y huellas verificadas. Sustituido por R2-06. |
| 160 | 41.692.719 | R2, `r2d/candidate-after.sha256` | Instalación limpia y huella verificada. Candidato actual. |

Android Build Tools 36.0.0. `dotnet workload list` informa manifiestos 10.0.400-manifests.a3b2712e sin enumerar cargas instaladas. Está presente el paquete Microsoft.Android.Sdk.Windows 36.1.69. Los APK usan SDK mínimo 23, destino 36, ABI arm64-v8a y x86_64, 106 bibliotecas AOT arm64 y tráfico sin cifrar deshabilitado. Los registros de compilación de 156 y 159 incluyen optimización por recorte.

**Recordatorios.** Los [permisos declarados](../../src/TravelCompanion.Mobile/Platforms/Android/AndroidManifest.xml#L8) incluyen notificaciones, reinicio y alarmas. En los seis APK, `aapt dump xmltree` confirma la ausencia de ReservationAlarmReceiver y ReservationBootReceiver. El receptor de transporte de Google es de otra biblioteca. El [perfil de beta](../../src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj#L72) excluye la implementación de Android y [registra el servicio inactivo](../../src/TravelCompanion.Mobile/MauiProgram.cs#L163). En el teléfono se comprobó que POST_NOTIFICATIONS seguía denegado. No se habilitaron avisos.

### A05 · Recuperación de la base de prueba y de las fuentes

**Datos iniciales.** Se restauró la copia posterior a la migración del 19 de diciembre, anterior a las altas de esta prueba. Se utilizó el verificador local `artifacts/beta06/Test-BackupRestore.ps1` con `-ExpectBeta` en PostgreSQL 17 temporal, solo loopback, TLS con verificación completa y autenticación SCRAM. Se comprobó que el script era idéntico al preservado junto a la copia. Se agregaron en memoria consultas de recuento al verificador. La adaptación del esquema temporal excluyó 509 instrucciones de metadatos `pg_attver`. El archivo de respaldo mantuvo su huella y se confirmó la eliminación del clúster temporal.

- Resultado de la segunda restauración. Cuatro titulares distintos, cuatro permisos Builder activos con PIN configurado, sin viaje asignado, sin revocación y sin fecha de caducidad. Cero viajes de esos titulares, cero reservas, propuestas y sesiones. Tokio, Kioto y Osaka habilitadas. Última migración `20261217183000_AddReservationTransferAndCreationHash`.
- El primer intento restauró los datos y falló en una consulta adicional que buscaba una tabla de recomendaciones inexistente. Se confirmó la limpieza de ese intento. La [base relacional excluye el catálogo](../../src/TravelCompanion.Api/Data/TravelCompanionDbContext.cs#L137). La [fuente interna](../../src/TravelCompanion.Api/Services/InternalTestProviders.cs#L16) utiliza el [catálogo sintético](../../src/TravelCompanion.Api/Services/InternalBetaCatalog.cs#L18) del mismo SHA. La verificación corregida consulta propuestas y comprueba el origen de catálogo por separado.
- La copia sirve para preparar una **instancia aislada en blanco** con sus credenciales en custodia. No incluye los viajes ni las revisiones obtenidas después. No se restauró sobre Render, no se cambió su lista de acceso y no se copió ningún respaldo al repositorio. La [siembra remota](../../src/TravelCompanion.Api/Data/InternalBetaAccounts.cs#L51) preserva los cuatro accesos existentes. Reejecutarla no vacía sus viajes. Para repetir altas remotas hacen falta un entorno autorizado y datos independientes, preservando la beta actual.

**Reproducción de fuentes.** `git archive` con la configuración de Windows produjo CRLF y la comprobación inicial de `git apply` rechazó el parche. Se verificó la restauración en una carpeta temporal con finales LF explícitos. El primer cotejo dio 179 archivos idénticos, 166 con diferencia solo de CRLF y 38 con finales mixtos. Ninguna otra diferencia. Se preservó en `r2d/eol-160.json` el patrón de finales de línea y la huella de las cuatro pruebas modificadas. El segundo ensayo, independiente de las fuentes del directorio de trabajo, reconstruyó exactamente 383/383 insumos del manifiesto y 4/4 archivos de pruebas. Los cambios siguen locales. La reconstrucción acredita las fuentes del APK preservado, sin afirmar que una nueva firma genere los mismos bytes.

<details>
<summary>Verificación local ejecutada desde la raíz con Python 3, Git y los artefactos conservados</summary>

```python
from pathlib import Path
import hashlib, io, json, subprocess, tempfile, zipfile

ev = Path("artifacts/beta06/physical/m11-00/r2d").resolve()
sha = lambda b: hashlib.sha256(b).hexdigest().upper()
record = (ev / "eol-160.json").read_bytes()
assert sha(record) == "EB3C5E702AE1580623ED89A89D8821C99A1A1DC8F7AEBF7F78DCFA83F00C5931"
meta = json.loads(record)
patch = ev / "mobile-160.patch"
manifest = ev / "candidate-after.sha256"
assert sha(patch.read_bytes()) == meta["patch"]
assert sha(manifest.read_bytes()) == meta["manifest"]
files = {s[66:]: s[:64] for s in manifest.read_text(encoding="utf-8-sig").splitlines()}
assert len(files) == 383
files.update(meta["additionalChecks"])
archive = subprocess.check_output(["git", "-c", "core.autocrlf=false", "-c", "core.eol=lf",
    "archive", "--format=zip", meta["base"], "src", "tests", ".gitattributes",
    "global.json", "Directory.Build.props", "TravelCompanion.sln"])
with tempfile.TemporaryDirectory(prefix="m11-check-") as tmp:
    lab = Path(tmp)
    with zipfile.ZipFile(io.BytesIO(archive)) as src:
        src.extractall(lab)
    for check in (["--check"], []):
        subprocess.run(["git", "-c", "core.autocrlf=false", "apply", "--no-index",
                        *check, str(patch)], cwd=lab, check=True)
    for name, mode in meta["crlfExceptLfLines"].items():
        assert name in files
        f = lab / name
        lines = f.read_bytes().split(b"\n")
        lf = set() if mode == "CRLF" else set(mode)
        for i in range(len(lines) - 1):
            if i + 1 not in lf:
                lines[i] += b"\r"
        f.write_bytes(b"\n".join(lines))
    for name, expected in files.items():
        assert sha((lab / name).read_bytes()) == expected, name
    print(len(files), "archivos verificados")
```

</details>

### Cotejo de los 36 controles de la beta

Lectura conjunta de [criterios](../../PLAN_MEJORAS_04.md) y [verificación anterior](../../VERIFICACION_04.md). La columna central distingue la ejecución de M11-00 de los antecedentes de laboratorio. Una comprobación de 155 solo acredita esa versión. La última columna delimita lo que falta para cerrar esta beta.

| ID | Evidencia actual o antecedente | Límite o repetición necesaria |
|---|---|---|
| ENT-01 | El perfil de laboratorio y su loopback se ensayaron en la ronda 04. Aquí se usó HTTPS con datos sintéticos. | Conservar separados los perfiles. |
| ENT-02 | Free sin identidad y cuatro titulares Builder verificados simultáneamente. Revocación de sesión por cierre en HTTPS. | Ningún alias remoto en solo lectura o con acceso vencido. |
| ENT-03 | Fechas y hoteles en A03. Catálogos de Osaka con y sin oferta en HTTP. | El remoto solo tiene el conjunto con oferta. |
| ENT-04 | Referencia local en la ronda 04. Antes y después de R1 se identifican con manifiestos. | Faltan medidas comparables en HTTPS. |
| MAP-01 | S01 en 155, 156, 158, 159 y 160. Marcadores y fichas de dos ciudades en ES y EN al 100 % en 160. | 150 % bloqueado. |
| MAP-02 | S02. Flechas, cambio, superposición, doble toque y salida sin red. En 159 se recuperó Osaka tras un error. En 160 se repitieron cinco salidas. | Ciudad sin marcadores probada en lógica. |
| LOC-01 | Permisos denegados durante los viajes, sin nueva petición automática observada. | Reanudación y arranque probados en 156. |
| LOC-02 | Solicitud explícita y recuperación ensayadas en emulador en 04. | Sin cambios de permiso en el teléfono del titular. |
| BUS-01 | Selección de hoteles del catálogo en A03. Antecedentes de fallo de catálogo en 04. | No se provocó caída del proveedor remoto. |
| BUS-02 | Dirección manual V7. Proveedor simulado en 04. | Validación de selección externa limitada al doble. |
| BUS-03 | BetaJourneys confirmado en cuatro variantes, cero llamadas a Places. | Aplicación de la idea de D10 verificada en 156. |
| BUS-04 | Fuera de alcance de esta beta sin gasto. | Antes de ofrecer Places real. |
| TRA-01 | Trenes V14 y V21. Ambas llegadas de V14 editadas y restauradas en la instalación limpia. | Relectura HTTPS y copia sin red. |
| TRA-02 | Ciudades antes y después de los trenes en V14. Caso vacío en laboratorio. | Conservar el control al repetir D10. |
| TRA-03 | Cambio de llegada con los mismos ID en V14. Quitado en pruebas de 04. | Sin ensayo de eliminación en el Samsung. |
| UX-01 | Pasa en 156. Ficha de cena sin dirección y recomendación con dirección en ES y EN. | Dos pruebas de recursos y accesibilidad aprobadas en ScheduleItemDetailTests. |
| UX-02 | S08 parcial. Se alcanzan las cuatro acciones al desplazar la ficha. Zoom verificado en cuatro pantallas. Calendario, teclado y consulta larga en 160. Borrado en 162 ES. | Quedan EN de R3, textos largos en fichas, 150 % y área efectiva completa de pines. |
| VIA-01 | Altas de los tres viajes en 155. En 156, recuperación por PIN en tres instalaciones limpias. | Las altas originales ya existían en el servidor al reinstalar. |
| VIA-02 | V7 en 155 y 156. Una idea y tres actividades tras reingreso. | En 156 se descartó la propuesta, sin agregar otra idea al V7 existente. Revisar la explicación de cercanía. |
| VIA-03 | V14 conservó la primera semana. R1 falló en 155 y pasó en 156. | D7/8, ambas llegadas y actividad de D10 verificadas tras reinstalar. |
| VIA-04 | V21, tres ventanas, cuatro bases y 86 actividades. | Relectura limpia en 156. Las semanas se generaron en 155. |
| VIA-05 | Horarios, bases, huecos y selección de catálogo en BetaJourneys. | Sin concluir viabilidad geográfica a partir de datos sintéticos. |
| INT-01 | S07 PostgreSQL y doble toque A01. | Pérdida del acuse en laboratorio. |
| INT-02 | S07 cambió un tren desde otra sesión y rechazó la versión obsoleta. | No inyectar fallos en Render. |
| INT-03 | V21 en 156. La copia anterior siguió disponible en D1, D7/8, D14/15, D18 y D21 sin red. Descarga reintentada y validada en D20. | Reanudación con sesión aún válida. |
| INT-04 | Pasa en 155 y 156. En 156, revisión 9 durante el corte, 10 al reintentar, 11 al restaurar la hora original. | Se confirmó una sola edición efectiva y los 86 ID conservados. |
| INT-05 | Cambio de titulares en 155, 156 y 160. Dos cierres de Control seguidos de 401 y lectura 200 de V7, V14 y V21. S06 incluye 12 casos de API sobre las fuentes reconstruidas. | Faltan accesos restringidos, respuesta tardía y dos viajes del mismo titular en pantalla. |
| MED-01 | Cinco muestras locales por escenario registradas en 04. | No hay cinco muestras remotas equivalentes. |
| MED-02 | En 159 se midieron memoria, vistas y actividades en V7 y V21 durante diez cambios de día. | Falta una traza de retención con ciclos repetidos en condiciones equivalentes. |
| REL-01 | Origen y perfil de beta, verificación de firma, manifiestos y copias instaladas. | Verificado en este Samsung. |
| REL-02 | CI de la base y pruebas del cambio local descritas arriba. | No atribuir el resultado de CI al parche aún sin publicar. |
| REL-03 | Manifiesto, SQL y DLL de la API desplegada cotejados con GitHub Actions. | Solo acredita el SHA remoto. |
| REL-04 | Salud, base, escritura única y reingreso en 155, 156, 159 y 160. Respaldo y retorno en el registro local de Render. | Verificado sobre la misma API. |
| FIN-01 | Instalaciones limpias de 156 y 159, firma y SHA comprobados. Recuperación por PIN en ambos. Las comprobaciones sin red por viaje corresponden a 156. | Repetir las altas completas de cada viaje con estados remotos nuevos en el candidato definitivo. |
| FIN-02 | Ficha A04 preparada. | Diferida a pedido del titular. |
| FIN-03 | Esta matriz identifica los 36 controles y la omisión de CI. | Repetir la revisión de evidencias después del ensayo final. |

### Decisión

**M11-00 sigue abierto.** El APK 162 incluye R1, R2 y R3. Se preservan los artefactos, incluido el APK original. La CI y el despliegue mencionados al inicio corresponden al SHA base. La integración en main fue solicitada por separado y no implica el cierre de estos criterios. No iniciar M11-01.

| Responsable o requisito | Próxima verificación |
|---|---|
| Titular del Samsung | Autorización de reinstalación y desbloqueo recibidos. Para sesiones posteriores se requerirá el teléfono desbloqueado manualmente. |
| Desarrollo, R1 y A01 | R1 comprobada en 156 con V14 y relectura en 159. A01 repetida en 159 y 160 con V7 y los tres ID conservados. |
| Desarrollo, A02 y S08 | El [calendario](../../src/TravelCompanion.Mobile/Pages/SchedulePage.xaml.cs#L233) lee la escala del sistema. [Los diagnósticos de revisión](../../src/TravelCompanion.Mobile/Services/ReviewPerformancePolicy.cs#L6) son de otro perfil y no proporcionan un ajuste de escala. El APK 160 carece de ajuste propio, quedan bloqueadas ES y EN al 150 %. Preservar la escala del teléfono. Para la próxima ronda se necesita una opción limitada a la app. R2 cierra el zoom. El marcador de la ficha responde fuera de su caja. El muestreo se describe en R2-06. |
| Entorno de pruebas, A03 | Base de partida restaurada y comprobada en laboratorio. Se necesita un entorno remoto aislado para las altas completas, y perfiles para cambios de acceso y dos viajes del mismo titular. |
| Persona externa, A04 | Diferida por pedido del titular. Se conserva la ficha de observación para otra ronda. |
| Desarrollo, A05 | Reexaminar los controles y omisiones de [VERIFICACION_04](../../VERIFICACION_04.md) con la versión definitiva. Archivar evidencia y etiquetar una referencia solo cuando pase. La base gratuita de Render vence el **18 de enero de 2027** según el registro del entorno. Preservar evidencia antes de esa fecha o repetir con una base nueva. |

En el primer cierre de 160 se verificaron APK 160, inicio de sesión visible, idioma de la beta restituido, ajustes de pantalla originales, ubicación y notificaciones denegadas, cero túneles, cadena de red desactivada y permiso de red restaurado para la beta. El inventario `r2d/screenshots.sha256` reúne 534 capturas locales de la sesión. Su SHA-256 es `DB18089C7082A74CD4A7CC123B645BC4463CD949B2F3F3758550F53C868E2976`. Se verificaron el parche de código, los enlaces locales del informe, el estado de Git y `git diff --check`. Sin cambios en el índice, el backend o el despliegue. Los archivos ajenos al control se conservaron. No se generó un commit.
