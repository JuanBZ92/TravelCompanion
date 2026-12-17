# Pruebas del viaje con acceso pago

17 de diciembre de 2026 · Base de producto `a78ef115b7c215907250531ac31bdc820f030d69`

**Objetivo.** Una persona que ya pagó recibe su cuenta y PIN, arma un viaje propio y recupera lo guardado al volver a entrar. En la búsqueda de lugares, primero se usa el catálogo YUKU autorizado. Se consulta Google Places si no hay coincidencias y el permiso lo permite. Abrir Google Maps para navegar es una acción independiente.

### Resultado y prioridades

**Recorrido principal comprobado con un titular sintético.** Se creó un viaje, se recuperaron los dos hoteles desde otra instalación, se añadió un tren y se guardó una visita del catálogo. Pasaron 68 controles automatizados enfocados. La validación completa sigue abierta.

1. **PAGO-05 · Definir la hora del transporte.** La [agenda leída desde la API](../../artifacts/impl08/paid-journey/android-review/reload-3.json) devuelve `Asia/Tokyo` para el viaje y `Europe/Paris` para el tren de las 09:00. El [editor de hora exacta](../../src/TravelCompanion.Mobile/ViewModels/ItineraryItemEditorViewModel.cs#L33) toma la zona del teléfono. Se recomienda usar la zona de salida del transporte, indicar la zona al editar y probar el recordatorio desde otro huso. No se comprobó un aviso a una hora incorrecta.
2. **PAGO-12 · Evitar el mensaje de vacío y el autocompletado innecesario.** En el traslado, escribir `Tokyo` en Lugar mostró [Demo A y Demo B junto con «No encontramos coincidencias»](../../artifacts/impl08/paid-journey/android-review/60-transfer-catalog.png). Se registraron [dos solicitudes de autocompletado al backend](../../artifacts/impl08/paid-journey/android-review/transfer-requests.txt). Repetir hasta obtener solo los resultados válidos, sin ese mensaje y sin ninguna llamada a autocompletado.
3. **PAGO-11 · Mantener el cambio desde Free como prueba separada.** L-80 registró un cierre de Android al cambiar de PIN desde Free. El ingreso directo por PIN funcionó en este ensayo. Falta repetir la transición después de corregir el cierre.

### Criterios de aceptación

| ID | Flujo y condición para aprobar | Control previsto | Estado |
|---|---|---|---|
| PAGO-01 | Pago simulado verificado para el titular correcto. Repetir el comprobante no genera otro cargo registrado. | API de compras con verificador de pruebas | API aprobada con verificador simulado. No acredita emisión de PIN, facturación ni renovación. |
| PAGO-02 | PIN de una cuenta activa sin viaje. Entrar sin la demo, con mapa completo, edición y configuración pendiente. | Login y permisos de Builder | API y Android aprobados para la cuenta sintética. |
| PAGO-03 | Guardar siete días en dos ciudades con hoteles y direcciones. El día compartido usa la base de llegada. | Configuración, agenda y recarga | API y Android aprobados. |
| PAGO-04 | Rechazar fechas invertidas, huecos y solapamientos de varios días. No crear un viaje parcial. | Validación de configuración | API aprobada. Rechaza también 92 días y acortar el viaje perdiendo el tren. |
| PAGO-05 | Añadir un tren como plan personal con hora y duración el cuarto día. Recuperar título, fecha, inicio y fin. | Editor y agenda | API y Android aprobados para el alta y duración. Revisar la zona horaria. |
| PAGO-06 | Una coincidencia del catálogo evita la llamada externa y se puede incorporar al viaje con su identificador de YUKU. | Mapa, buscador y guardado | API, Mapa y Android aprobados con Demo B. |
| PAGO-07 | Sin coincidencias, consultar al proveedor simulado solo si se permite y guardar el lugar con su identificador externo. | Buscador paginado y agenda | API y lógica de Mapa aprobadas con doble. Sin resultados en Android con Google desactivado. |
| PAGO-08 | Interrupción después de guardar. Al reenviar la misma operación queda un solo plan y no avanza dos veces la revisión. | Alta y reintento | API y lógica de reintento aprobadas. No se cortó la red del dispositivo durante una escritura. |
| PAGO-09 | Al volver a entrar con el mismo PIN, recuperar el mismo viaje, tramos, hoteles y planes. | Logout, nuevo cliente y lectura de agenda | API y Android aprobados, incluida una instalación nueva. |
| PAGO-10 | La cuenta ajena, el acceso revocado o vencido y el viaje Free no heredan permisos del viaje pago. | Aislamiento y cambio de viaje | API aprobada con permisos mixtos y selección de viaje ajeno. Cambio de titular en Android pendiente. |
| PAGO-11 | Si ya existe un borrador Free, promoverlo sin duplicar el viaje. Probar también el cambio de PIN desde Free. | Canje simulado y Shell Android | Canje automatizado aprobado. Cambio de PIN en Android bloqueado en L-80. |
| PAGO-12 | En hoteles y en el editor, una coincidencia válida evita consultas externas, incluso el día de traslado. | Sugerencias y conteo de llamadas | **Falló en el editor de traslado**. Dos resultados propios y dos solicitudes a autocompletado. Hotel con caché aprobado. |
| PAGO-13 | Ante pérdida de red, proveedor sin resultados o respuesta tardía, conservar los planes y ofrecer salida o reintento sin confirmar un guardado falso. | Mapa, editor y reanudación | Parcial. Respuesta tardía y fallo al buscar probados en lógica móvil. Agenda ya cargada visible sin el túnel. Faltan descarga completa y escritura sin red. |
| PAGO-14 | Recorrido de Android desde una instalación limpia, con PIN, etiquetas ES/EN y texto ampliado. | APK de revisión y API local | Parcial. Android ES en AVD. Faltan EN, texto ampliado y teléfono físico para este flujo. |
| PAGO-15 | Pedir una propuesta de siete días sin modificar los planes ya guardados hasta aceptarla. | Planificador y agenda | API local aprobada. Generación y aplicación en Android pendientes. |

### Datos y preparación

El caso principal parte de un pago ya aceptado y un **PIN de cuenta con permiso para crear un viaje** (`Builder` y `SelfServiceBuilder`). Se espera un permiso activo, sin prueba gratuita y sin viaje todavía. El PIN de un viaje curado (`Trip`) sirve como control de solo lectura del itinerario. Los dígitos del PIN no determinan los permisos.

Se distinguen tres controles. La verificación de compra usa evidencia de tienda simulada. El PIN de la API interna se genera para un titular sintético con permiso de edición. Por separado, las autorizaciones de catálogo determinan qué contenido puede ver. No se presupone que todo pago desbloquee cualquier paquete, que el sistema facture renovaciones o que la tienda entregue automáticamente un PIN. Para una compra dentro de la app se debe verificar también la vinculación al titular y al viaje.

**Entorno local en esta máquina.** En PowerShell 7 desde la raíz, con .NET 10 y PostgreSQL 17 disponibles, ejecutar el iniciador existente en una terminal independiente. Mantenerlo abierto durante la prueba. Genera otra base y otro PIN en cada ejecución. El PIN se usa solo en la pantalla de acceso y no se anota en la evidencia.

```powershell
$review = 'artifacts/impl06/candidate-5f87019f'
pwsh -NoProfile -File "$review/Start-InternalTest.ps1"
```

En otra terminal, usar un AVD limpio y descartable con Google Play y sin cuentas personales. Comprobar el serial con `adb devices`, el paquete ausente y el puerto libre en la lista de reenvíos. Sustituir el serial del ejemplo por el de esa sesión.

```powershell
$serial = 'emulator-5582'
$review = 'artifacts/impl06/candidate-5f87019f'
adb -s $serial shell pm list packages com.yuku.travelcompanion.review
adb -s $serial reverse --list
adb -s $serial install -t "$review/review.apk"
adb -s $serial reverse tcp:5289 tcp:5289
```

Abrir la app de revisión. Para cerrar, retirar el reenvío creado con `adb -s $serial reverse --remove tcp:5289` y pulsar Entrar en la terminal de la API. El iniciador y el APK son artefactos locales ignorados. La suite automatizada de abajo se puede ejecutar desde los archivos del repositorio sin esos artefactos.

| Campo | Valor para repetir la prueba |
|---|---|
| Fechas | Del 10 al 16 de mayo de 2027, siete días inclusive. En el AVD se puede usar un período equivalente de siete días, registrando la fecha exacta. |
| Primer tramo | Tokyo, días 1 a 4. Hotel `Sakura QA`, dirección `Base A, Tokyo`. |
| Segundo tramo | Kyoto, días 4 a 7. Hotel `Kamo QA`, dirección `Base B, Kyoto`. La base del día 4 es Kyoto. |
| Transporte | Día 4, tren Tokyo–Kyoto, 09:00 a 11:15, 135 minutos. Plan personal con hora exacta. Anotar la zona del equipo y la del viaje sin cambiar el reloj del dispositivo. |
| Catálogo en Android | Buscar `Demo B` en Tokyo, fuera de la selección Free, y `Demo C` en Kyoto. Los tres lugares internos son genéricos. Introducir los hoteles a mano. |
| Pruebas con dobles | Museo Sakura o Sakura Inn como coincidencias del catálogo y Ramen Nube o Kamo como búsquedas sin coincidencia. El perfil interno desactiva Google Places. Los dobles comprueban solicitudes, resultados y errores sin consumir cuotas. |

### Guion para Android

1. **Cuenta.** Usar «Ya tengo un viaje» → PIN → «Abrir viaje». Comprobar que no aparece el contador de prueba. En el primer ingreso, ir de Mapa a Viaje y abrir «Primero, las bases». No iniciar el recorrido principal con «Crear mi viaje», que corresponde a Free.
2. **Bases.** Elegir Llegada y Salida. Completar la primera ciudad, pulsar «+ Agregar otra ciudad» y ajustar los tramos. Cargar los hoteles, desplazar el formulario con el teclado abierto y pulsar «Crear itinerario». Revisar el día 1, el cambio de hotel del día 4 y el último día. Cambiar solo el alojamiento desde «Opciones del viaje» → «Mi itinerario» → «Editar itinerario» y guardar de nuevo.
3. **Transporte.** En Viaje → Itinerario, elegir el día 4 y tocar el botón de agregar de Mañana. Completar «Nuevo plan», activar «Definir hora exacta», elegir la hora y duración, y agregar. Comprobar que aparece una vez. Intentar añadir un plan a la misma hora y cancelar el aviso. El billete, si se prueba, se adjunta aparte en Carpeta → Transporte. Registrar el tren no compra un pasaje.
4. **Recomendaciones.** Buscar una coincidencia propia en Mapa y abrirla. Agregarla a una tarde del itinerario, comprobar día, nombre y persistencia. En el proveedor de prueba usar otra consulta sin coincidencias y verificar que se invoca una sola vez. Probar también resultado vacío, fallo y nueva búsqueda antes de recibir la primera respuesta. Abrir Google Maps por decisión del viajero no cuenta como búsqueda externa automática.
5. **Traslado.** En el editor del día 4 buscar un texto que solo coincida en Tokyo. Con la regla pedida, cualquier coincidencia válida en el ámbito de búsqueda debe evitar Google. Medir llamadas al proveedor, no solo el orden visual. Repetir con caché vacía y catálogo disponible en el servidor.
6. **Cambios y recuperación.** Intentar acortar las fechas dejando fuera el tren. Debe impedirse sin perder datos. Cerrar y reabrir, salir y volver a entrar por PIN con conexión. Verificar los dos hoteles, la zona horaria y un único ejemplar de cada plan. En otro dispositivo o sesión comprobar que una revisión antigua no sobrescribe la nueva.
7. **Propuesta de itinerario.** Con el tren y la visita ya guardados, abrir el planificador y pedir los siete días desde la llegada. Anotar los lugares sugeridos, su origen y los huecos. Descartar la propuesta y verificar que la revisión, el tren y la visita siguen iguales. En una segunda pasada aceptar una sugerencia, volver a entrar y comprobar que se añadió una sola vez y que ambos planes se conservaron. Si falta contenido, distinguir un catálogo escaso de un error del proveedor.
8. **Sin conexión.** Guardar para usar sin conexión y esperar el fin de descarga. Interrumpir solo la API local con la sesión abierta. Leer el itinerario, intentar guardar y volver a conectar. Confirmar que no se anuncia un éxito falso y que el reintento no duplica datos. Probar por separado la denegación de un permiso ya revocado.
9. **Cambio de cuenta.** Verificar que otro titular no vea fechas, hoteles, notas ni planes del primero. El canje del mismo borrador Free es otro recorrido. Requiere conservar el viaje. No confundirlo con salir de Free para acceder a otro titular con su PIN. El canje y los pagos reales están inhabilitados en el perfil interno.

Registrar para cada ronda el ID, fecha, SHA, versión, dispositivo, idioma, escala, resultado esperado y real y evidencia sin secretos. Conservar los ajustes del equipo, usar PIN y no activar TalkBack.

### Evidencia en Android y PostgreSQL

Se usaron dos instalaciones limpias en emuladores descartables Pixel 6 con Android 16 API 36 x86_64, en español, fuente 1,0. Se verificó el APK interno 1.0 (155) `com.yuku.travelcompanion.review` de la base indicada. [Huellas SHA-256 de los archivos de pruebas, TRX, APK y API](../../artifacts/impl08/paid-journey/snapshot.sha256). El producto no cambió. Se reutilizó ese APK y la API compilada con datos sintéticos, PostgreSQL 17 nuevo y `InternalTesting` activo. El [registro HTTP reducido](../../artifacts/impl08/paid-journey/android-review/final-api.txt) incluye también lecturas de comprobación desde clientes independientes.

| Control | Observación |
|---|---|
| Inicio y bases | En la primera instalación se ingresó con el PIN temporal. [La pantalla de configuración](../../artifacts/impl08/paid-journey/android-review/08-bases.png) mostró del 17 al 23 de diciembre de 2026. Se aceptó ese intervalo y se modificó la fecha de llegada a Kyoto al día 20 para compartir la fecha del traslado. Se guardaron [ambos hoteles](../../artifacts/impl08/paid-journey/android-review/16-hotels.png) con sus direcciones. El PUT devolvió 200. La [lectura independiente](../../artifacts/impl08/paid-journey/android-review/reload-1.json) devolvió los mismos datos. |
| Recuperación en otra instalación | Con el mismo PIN, la segunda instalación abrió el viaje. [Tokyo](../../artifacts/impl08/paid-journey/android-review/56-deny.png) conservó Sakura QA y el [día 20](../../artifacts/impl08/paid-journey/android-review/58-kyoto.png) mostró Kamo QA. Se rechazó el permiso de ubicación y se pudo seguir. |
| Tren desde el editor | El [horario elegido](../../artifacts/impl08/paid-journey/android-review/64-done.png) fue 09:00 y la duración fue 135 minutos. El POST devolvió 200 y [la agenda](../../artifacts/impl08/paid-journey/android-review/65-train.png) mostró una sola vez 09:00–11:15. [Lectura de la API](../../artifacts/impl08/paid-journey/android-review/reload-2.json). |
| Catálogo y búsqueda vacía | El mapa encontró [Demo B](../../artifacts/impl08/paid-journey/android-review/67-catalog.png) localmente. Desde la ficha se añadió al 17 por la tarde. Con [Ramen Nube](../../artifacts/impl08/paid-journey/android-review/73-empty.png) hubo un POST de búsqueda y un vacío legible, como corresponde al proveedor deshabilitado. Buscar [Demo C](../../artifacts/impl08/paid-journey/android-review/74-kyoto.png) recuperó resultados propios. |
| Persistencia de los dos planes | Un segundo POST devolvió 200. Una [sesión independiente](../../artifacts/impl08/paid-journey/android-review/reload-3.json) confirmó una visita de origen `YukuRecommendation` y un tren de origen `Manual`. Tras cerrar el proceso, volver a abrir y autenticarse por PIN, se vio [la visita del día 17](../../artifacts/impl08/paid-journey/android-review/79-visit.png). Se retiró el túnel local y se siguió viendo [el tren del día 20](../../artifacts/impl08/paid-journey/android-review/81-offline-train.png). Se restableció el túnel para el control siguiente. |
| PAGO-15 · Propuesta automática | El planificador debe proponer siete días sin modificar el itinerario antes de la aceptación. Con el viaje ya creado se envió `POST /api/ai/day-plans` a la API local con la revisión vigente, el inicio del viaje, siete días y un nuevo identificador de operación. Devolvió 200, siete días, dos paradas y 26 franjas sin sugerencia. Se comparó la misma revisión y los dos elementos guardados antes y después. [Resultado](../../artifacts/impl08/paid-journey/android-review/planner-3.json). No se aplicó la propuesta. El [planificador móvil](../../artifacts/impl08/paid-journey/android-review/83-planner.png) se mostró sin conexión. No se validó la generación desde la pantalla ni la búsqueda externa automática para completar huecos. |

**Límites de la ronda.** [Gboard se bloqueó](../../artifacts/impl08/paid-journey/android-review/gboard.txt) durante la edición en el primer emulador. Se repitió el recorrido de edición en otro AVD limpio con la misma API y DNS restringido a loopback. La segunda instalación permitió escribir y guardar. No hubo cartografía base en esa ronda y Android indicó falta de conexión en el planificador aunque la API local siguió accesible por ADB. No se probaron notificaciones reales, compras comerciales, Google Places real, navegación externa, TalkBack ni biometría. Se retiraron los reenvíos, se detuvieron los procesos de prueba y se eliminaron ambos AVD. No se modificó el teléfono del usuario.

### Comprobación automatizada

Las pruebas de API usan servidor ASP.NET Core de pruebas, EF Core en memoria y proveedores simulados. Las de lógica móvil usan los ViewModels de la app con dependencias de prueba. En estos controles no se gastan cuotas de mapas ni se crean compras reales.

```powershell
$out = Join-Path $PWD 'artifacts/impl08/paid-journey'
$opts = @('--artifacts-path', "$out/cpu", '--verbosity', 'minimal', '-c', 'Release',
          "-p:RestoreSources=$HOME/.nuget/packages", '-p:NuGetAudit=false', '--results-directory', $out)
$api = 'FullyQualifiedName~BuilderSetupEndpointTests|FullyQualifiedName~Purchase_evidence_must_match_the_intent_account_and_active_retry_is_idempotent|FullyQualifiedName~Late_store_confirmation_restores_the_snapshotted_draft_with_the_same_trip_id|FullyQualifiedName~Mixed_account_|FullyQualifiedName~Paid_pin_promotes_the_same_draft_to_builder_access|FullyQualifiedName~Paid_catalog_includes_locked_places_but_excludes_unpublished_places|FullyQualifiedName~ItineraryBuilderServiceTests'
$mobile = 'FullyQualifiedName~CatalogAccessTests|FullyQualifiedName~BuilderSetupViewModelTests|FullyQualifiedName~ItineraryCreationRetryTests|FullyQualifiedName~ReservationLocalTimeTests'
dotnet test tests/TravelCompanion.Api.Tests/TravelCompanion.Api.Tests.csproj @opts --filter $api --logger 'trx;LogFileName=api-final.trx'
dotnet test tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj @opts --filter $mobile --logger 'trx;LogFileName=mobile-final.trx'
```

| Resultado en Release | Casos aprobados | Fallos | Omitidos |
|---|---:|---:|---:|
| [API](../../artifacts/impl08/paid-journey/api-final.trx) · Configuración 11, compra simulada 2, acceso y canje 10, itinerario 9 | 32 | 0 | 0 |
| [Lógica móvil](../../artifacts/impl08/paid-journey/mobile-final.trx) · Configuración 9, catálogo 9, reintentos 11, horarios 7 | 36 | 0 | 0 |
| **Selección ejecutada** | **68** | **0** | **0** |

Requiere SDK .NET 10 y paquetes ya restaurados en esta máquina. Se cuentan los casos de las pasadas finales. Los resultados incluyen controles existentes y las pruebas añadidas en esta entrega.

- [Viaje pago por HTTP](../../tests/TravelCompanion.Api.Tests/BuilderSetupEndpointTests.PaidJourney.cs). Se usa el login real del servidor de pruebas. Hay una cuenta con permiso vigente y un PIN exclusivo de esa base efímera. Se guarda el tren, se descarta la primera respuesta sin leer el cuerpo y se repite la misma clave. Después se intenta acortar el viaje, se cierra la sesión y se verifica la agenda desde un cliente nuevo. El segundo recorrido guarda una visita YUKU y una cena obtenida mediante el proveedor simulado. También se ensayan fechas invertidas y un rango de 92 días.
- [Mapa](../../tests/TravelCompanion.Mobile.Tests/CatalogAccessTests.cs) y [hotel](../../tests/TravelCompanion.Mobile.Tests/BuilderSetupViewModelTests.cs). Se cuentan solicitudes, se comprueba que una búsqueda nueva no se reemplace con una respuesta vieja y se vuelve al catálogo tras un error. El [doble de la API](../../tests/TravelCompanion.Mobile.Tests/FreeMapStoreTestDependencies.cs) no utiliza la red.
- [Compra](../../tests/TravelCompanion.Api.Tests/CommercePlanningTests.cs), [canje](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.cs) y [permisos por viaje](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.MixedAccess.cs). Se comprueban por separado. Estas pruebas no conectan una pasarela comercial con el alta automática de la cuenta.

### Diferencia entre el mapa y el editor

En [Mapa](../../src/TravelCompanion.Mobile/ViewModels/MapViewModel.cs#L351) una coincidencia local evita la solicitud. El [buscador de la API](../../src/TravelCompanion.Api/Controllers/PlacesController.cs#L108) vuelve a comprobar el catálogo y exige permiso, petición explícita y cero coincidencias antes de consultar Google Places.

En [el editor](../../src/TravelCompanion.Mobile/ViewModels/ItineraryItemEditorViewModel.cs#L369) la búsqueda termina localmente cuando **todas** las ciudades del día tienen coincidencias. Si solo una las tiene, puede solicitar autocompletado para ambas. El [endpoint de autocompletado](../../src/TravelCompanion.Api/Controllers/PlacesController.cs#L29) no repite la comprobación de catálogo. Una caché local vacía tampoco demuestra que el catálogo del servidor esté vacío. PAGO-12 queda abierto para el editor. La prueba decisiva usa una coincidencia en Tokyo y ninguna en Kyoto y exige cero llamadas a Google para esa búsqueda. Un HTTP 200 del backend interno por sí solo no prueba una llamada a Google.
