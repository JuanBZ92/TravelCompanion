# Auditoría técnica de TravelCompanion

**16 de diciembre de 2026 · revisión parcial del árbol completo · solo lectura del producto**

La decisión inmediata es contener la exposición de credenciales. También hay tres fallos reproducidos fuera de la suite habitual que afectan al correo, al consentimiento y a la sincronización de cuentas gratuitas. La ejecución habitual con PostgreSQL registró 1.456 pruebas aprobadas, ninguna fallida y una omitida. Android y Windows compilaron en Release. iOS y Mac Catalyst quedaron pendientes.

## Cinco acciones prioritarias

| Orden | Decisión | Motivo |
|---|---|---|
| 1 | Contener y rotar secretos. Corregir importación y registros (SEC-01 a SEC-03). | Git contiene estados con valores sensibles. El importador copia un PIN de acceso en identificadores que llegan al registro de la API. |
| 2 | Corregir las escrituras de cuenta y el cierre de sesión (CTA-01 a CTA-03, H-01). | En dos pruebas dirigidas, el servicio confirmó o terminó sin error mientras la base conservaba valores anteriores. Una respuesta tardía puede además volver a publicar una sesión. |
| 3 | Proteger datos locales y respetar las denegaciones (DAT-01, ACC-01, ACC-02). | Un fallo al leer datos cifrados se confunde con ausencia. La puerta de entrada Free corta operaciones básicas y el cliente conserva permisos tras ciertas negativas. |
| 4 | Vincular escrituras al viaje y a la intención original (ITI-01, ITI-02, H-02). | Guardar desde el asistente puede afectar a otro viaje propio. El editor manual pierde la clave de repetición al volver a pulsar Guardar. |
| 5 | Alinear recepción y reproceso de compras antes de activar ventas (COM-01 a COM-03). | Una caída entre recibir y aplicar una devolución deja caminos de recuperación distintos. Un segundo defecto impide guardar el progreso del proceso en segundo plano. |

**Conservar.** El servidor valida propiedad y capacidades en buena parte de los servicios. Hay buenas soluciones locales para reutilizar, como el bloqueo por viaje, la revisión optimista, la clave de mutación de gastos, los recibos de planificación diaria y el rechazo de respuestas de contextos antiguos. Conviene mantener la separación entre IA del servidor y presentación móvil, las pruebas con PostgreSQL real, la validación del proveedor de compras y el soporte para clientes anteriores. No hay motivo para reescribir la aplicación por capas.

**Guía de lectura.** [Defectos](#defectos-comprobados) · [Hipótesis](#hipótesis-y-decisiones-que-requieren-prueba) · [Simplificación](#mejoras-opcionales-y-simplificación) · [Recorridos](#recorridos-de-integración-y-controles-efectivos) · [Plan de PR](#plan-de-pr-pequeños) · [Cobertura](#matriz-de-cobertura) · [Validación](#evidencia-reproducible-y-límites)

### Cómo interpretar el informe

- **P0** requiere contención inmediata o bloquea una salida que use ese flujo. **P1** corresponde al próximo ciclo de correcciones. **P2** admite entrega posterior acotada. **P3** requiere beneficio comprobable. Severidad describe impacto, prioridad incorpora exposición y dependencias. S indica cambio local, M varios componentes y L migración o coordinación operativa.
- **Reproducido** significa ejecución local de la condición indicada. **Estático** identifica una rama concreta en el código. Los efectos dependientes de concurrencia, datos o infraestructura ajena quedan condicionados. H identifica hipótesis y M mejoras opcionales. La aceptación de cada ficha propone una regresión pendiente, salvo evidencia expresamente indicada.
- Las referencias usan rutas relativas al árbol revisado y líneas inclusivas. `A/`, `M/`, `S/` y `W/` equivalen a `src/TravelCompanion.Api/`, `src/TravelCompanion.Mobile/`, `src/TravelCompanion.Shared/` y `src/TravelCompanion.Notifications.Worker/`. `TA/`, `TM/` y `TS/` equivalen a `tests/TravelCompanion.Api.Tests/`, `tests/TravelCompanion.Mobile.Tests/` y `tests/TravelCompanion.Shared.Tests/`. El sufijo `:línea` también identifica un punto dentro de un método más largo. Los binarios se referencian por entrada interna.

## Defectos comprobados

### Secretos y minimización de datos

#### SEC-01 · Estados de Terraform en Git
**Crítica · P0 · confianza alta · L · reproducido por inspección local**

Git sigue cuatro archivos en `infra/terraform/`. Se inspeccionaron los nombres de las entradas y la presencia de campos, sin volcar valores ni comprobar su vigencia.

| Archivo | Evidencia en el estado incluido |
|---|---|
| `tfplan-travelcompanion-sub` | Contiene `tfplan`, `tfstate` y `tfstate-prev`. Sin coincidencia de contraseña en los campos examinados. El plan binario no queda certificado. |
| `tfplan-travelcompanion-sub-continue` | Contraseña no vacía de `azurerm_postgresql_flexible_server` en ambos estados. |
| `tfplan-travelcompanion-sub-f1` y `tfplan-travelcompanion-sub-free` | Mismo tipo de campo en ambos estados. Cada `tfstate` tiene además cuatro recursos `azurerm_key_vault_secret` con valor y una cadena de Application Insights. No se presupone que todo sea una credencial activa. |

`infra/terraform/.gitignore:1-8` cubre `tfplan` y `*.tfplan`, pero deja los sufijos observados. `infra/terraform/main.tf:186-205` y `infra/terraform/main.tf:235-274` configuran PostgreSQL y secretos de Key Vault. Marcar variables como sensibles no impidió esta persistencia. `.dockerignore:5-14` sí excluye los planes. Falta excluir también `terraform.tfvars` del contexto de construcción que recibe `COPY . .` en `Dockerfile:11`. No se leyó ese archivo local. El plan de CI es opcional, con publicación como artefacto en `azure-pipelines.yml:298-344`.

**Impacto.** Una copia del repositorio puede conservar las credenciales incluso después de borrar archivos de la rama. No se ha comprobado uso indebido ni acceso público.

**Corrección mínima.** Restringir acceso a copias y artefactos, identificar recursos afectados con sus responsables y rotar los secretos vigentes y derivados. Retirar los cuatro planes del índice, ignorar `tfplan*` y variables privadas, bloquear futuros planes en CI. Tratar el saneamiento histórico como operación coordinada posterior. Acotar acceso y retención del plan opcional.

**Aceptación.** En clon limpio, ninguna ruta de estado o plan está versionada. Una muestra ficticia con sufijo falla en CI. El responsable verifica rotación y alcance histórico en un canal restringido, sin incluir valores en tickets o logs.

#### SEC-02 · El PIN del viaje forma parte de identificadores persistentes
**Alta · P0 · confianza alta · L · estático**

`A/Pages/Admin/TripImport.cshtml.cs:59-68` llama al importador protegido por AdminOnly. En `A/Services/TripWorkbookImportService.cs:540-551` y `A/Services/TripWorkbookImportService.cs:610-611` se lee y pasa el PIN. `CreateTripExternalId`, `SourceSlug` y `CreateTripUserEmail` en `A/Services/TripWorkbookImportService.cs:1574-1590` lo interpolan. `A/Services/TripWorkbookImportService.cs:176-239` identifica y guarda viaje y usuario, además del hash de acceso. El identificador llega a reservas en `A/Services/TripWorkbookImportService.cs:645-646` y `A/Services/TripWorkbookImportService.cs:748`, al log de éxito en `A/Services/TripWorkbookImportService.cs:261-271` y a `A/Pages/Admin/TripImport.cshtml:82-85`. `A/Controllers/AuthController.cs:250-264` también devuelve el correo de la cuenta al titular. La categoría de aplicación admite Information en `A/appsettings.json:9-13`.

**Impacto.** Quien consulta trazas o identificadores de una importación ordinaria puede recibir el PIN legible aunque el verificador utilice hash. El acceso a la página está restringido. No se leyeron registros reales.

**Corrección mínima.** Quitar el valor del log y de la confirmación inmediatamente. Revisar históricos y renovar PIN afectados. Usar una referencia estable opaca del origen, un correo sintético por identificador aleatorio y una migración de equivalencias para reimportar sin duplicar. Un hash simple de seis dígitos seguiría siendo predecible.

**Aceptación.** Importar dos veces un XLSX sintético y cambiar después el PIN. Conservar un viaje, enlaces y reservas manuales. Un marcador de prueba debe estar ausente de identificadores, correo, respuesta y captura de logs. El PIN anterior deja de autenticar.

#### SEC-03 · Registros con contenido de viajeros
**Media · P1 · confianza alta · S · estático**

`A/Services/TravelChatService.cs:1502-1536` registra `UnsupportedSample`. Normaliza, conserva hasta ocho palabras, disimula números y palabras largas, pero deja nombres o texto breve. `A/Services/UserInvitationSender.cs:10-18` registra el correo al simular una invitación, sin la contraseña. `W/Services/LoggingNotificationSender.cs:12-21` registra usuario, título y enlace de reserva. Es el emisor registrado en `W/Program.cs:16-18`. Solo llega a esa rama con avisos y dispositivos elegibles en `W/Services/TravelNotificationScheduler.cs:119-168`. El OTP de `A/Services/TransactionalEmailSender.cs:21-30` está limitado al flujo de desarrollo o pruebas examinado.

**Impacto y cambio.** Un operador de trazas puede recibir contenido privado. Dejar tipo, contadores, estado, latencia y correlación opaca. Revisar también el título de la recomendación en `A/Services/TravelChatService.cs:1471-1488` y usar la plantilla de ruta donde `A/Middleware/RequestObservabilityMiddleware.cs:27-45` registra rutas concretas.

**Aceptación.** Inyectar palabras, correo y reserva sintéticos y capturar mensajes, propiedades estructuradas y excepciones. Ningún marcador debe salir. Debe seguir siendo posible correlacionar el error con la petición.

### Cuenta, identidad y consentimiento

#### CTA-01 · Cambios sobre una entidad que EF no sigue
**Alta · P0 · confianza alta · S · reproducido con EF InMemory**

`A/Services/UserSessionService.cs:64-89` carga sesión y usuario con `AsNoTracking`. `A/Services/UserSessionService.cs:149-156` guarda esa instancia en el contexto de la petición. Dos escrituras usan la copia directamente.

| Flujo | Evidencia y resultado |
|---|---|
| Vinculación de correo nuevo | `M/Pages/AccountPage.xaml:47-55`, `M/ViewModels/AccountViewModel.cs:149-175`, `M/Services/TravelCompanionApiClient.cs:133-146`, `A/Controllers/AccountController.cs:24-30`. En `A/Services/EmailAccountService.cs:83-124`, `VerifyCodeAsync` reutiliza `source.User` cuando el correo aún no existe. En `A/Services/EmailAccountService.cs:182-204` consume el desafío y confirma el correo en el DTO. La sonda obtuvo correo nuevo y verificado en respuesta, correo anterior y sin verificar al releer, desafío consumido. La rama de cuenta existente consulta una entidad seguida. |
| Permiso de analítica | `A/Controllers/AccountController.cs:40-45` devuelve 204 si termina `UpdateAnalyticsConsentAsync`. `A/Services/EmailAccountService.cs:226-233` cambia la misma clase de copia y llama a `SaveChangesAsync`. La sonda partió de permiso concedido, lo retiró y recuperó concedido tras vaciar el seguimiento. |

**Impacto.** La recuperación en otro dispositivo puede fallar. La compra exige correo verificado en `A/Services/StorePurchaseService.cs:87-95`. La ingesta usa el consentimiento almacenado en `A/Services/ProductAnalyticsService.cs:33-43`. El filtro existe, pero puede operar con el valor anterior.

**Corrección mínima.** Recargar por ID el usuario activo con seguimiento dentro de la operación. Para consentimiento también vale un UPDATE condicionado que verifique filas afectadas. Mantener la lectura de sesión liviana y evitar adjuntar todo el grafo. Conservar controles de desafío, bloqueo y transacción.

**Aceptación.** PUT y GET en ámbitos diferentes, en ambos sentidos, y alta de correo nuevo con cierre y recuperación desde otra sesión. Repetir en PostgreSQL con respuesta perdida y desafío consumido. `TA/CommercePlanningTests.cs:177-201` asigna el permiso directamente y `TA/CommercePlanningTests.cs:344-371` recupera una cuenta ya existente.

#### CTA-02 · La negativa local puede desaparecer antes de sincronizar
**Alta · P1 · confianza alta · M · estático**

`M/Pages/AccountPage.xaml:119-125` y `M/ViewModels/AccountViewModel.cs:33-62` retiran el permiso local y limpian eventos, pero lanzan la escritura sin esperar. `PersistAnalyticsConsentAsync` en `M/ViewModels/AccountViewModel.cs:215-227` ignora el booleano de `M/Services/TravelCompanionApiClient.cs:231-236` y absorbe errores. Otro GET sustituye el valor local. Dos pulsaciones pueden completar fuera de orden. `A/Services/ProductAnalyticsService.cs:48-55` y `A/Services/ProductAnalyticsService.cs:68-86` vinculan eventos con identificadores de usuario o viaje. Revisar la promesa de anonimato en `M/Localization/AppResources.resx:216` y `M/Localization/AppResources.es.resx:216`.

**Impacto y cambio.** Tras desconexión o un fallo de servidor puede reactivarse la recopilación al abrir Cuenta. Conservar por usuario la última decisión pendiente, dar efecto inmediato a la negativa, serializar envíos y protegerse frente a GET antiguos. Aclarar el texto en ES y EN. Depende de CTA-01.

**Aceptación.** Retirar sin red, reiniciar, recibir un GET antiguo, alternar dos veces y cambiar de cuenta. Verificar que la decisión final prevalece y que no se emiten eventos de comportamiento durante la negativa. Probar aparte los eventos operativos del servidor.

#### CTA-03 · El cierre puede omitir la revocación remota
**Alta · P1 · confianza alta · M · estático, condicionado por el orden de finalización**

`M/Pages/AccountPage.xaml.cs:10-13` y `M/AppShell.xaml.cs:149-165` desembocan en `M/Services/SessionLogoutService.cs:22-50`. `LogoutAsync` inicia una lectura de token y llama enseguida a `BeginLogout`. Si SecureStorage responde después, `M/Services/AuthSessionService.cs:281-301` devuelve nulo porque cambió la versión o terminó la sesión en `M/Services/AuthSessionService.cs:386-426`. Se omite `M/Services/TravelCompanionApiClient.cs:290-295`. Solo la petición de `A/Controllers/AuthController.cs:243-248` alcanza `A/Services/UserSessionService.cs:159-181` por esta ruta.

**Impacto y cambio.** La salida local funciona, pero el token podría seguir vigente aun con red. Capturar bajo el mismo bloqueo la referencia de la credencial saliente y marcar salida inmediata. Leer solo esa credencial para revocación antes de borrarla. Mantener tiempo límite y limpieza en finally, sin relajar `GetTokenAsync` ni retener el secreto para futuros inicios.

**Aceptación.** Retardar la lectura como en `TM/AuthSessionAtomicTests.cs:157-173`. Comprobar bloqueo local inmediato, un único intento de revocación del token saliente, 401 al volver a usarlo tras acuse, salida sin conexión y cuenta siguiente intacta.

### Datos locales y autorización

#### DAT-01 · El lector confunde un error con una colección vacía
**Alta · P1 · confianza alta · M · conversión reproducida, daño final inferido del código**

`M/Services/OfflineCacheService.cs:48-122` intenta leer formato antiguo después de fallar la lectura cifrada. `TryReadEncryptedEntryAsync` en `M/Services/OfflineCacheService.cs:319-355` devuelve nulo ante errores y `GetOrCreateEncryptionKeyAsync` en `M/Services/OfflineCacheService.cs:358-395` puede sustituir una clave ausente o inválida. El catch exterior absorbe incluso cancelación. Con el tipo y opciones reales de la DLL Windows, un sobre sintético interpretado como `OfflineCacheEntry<string>` dio versión 2, valor nulo y fecha con cero ticks. Es suficiente para entrar en la ruta de migración o caducidad. No se descifró ningún archivo del usuario.

Un fallo de lectura seguido de una escritura puede sustituir el original en `M/Services/OfflineCacheService.cs:270-304`. Consumidores que asumen una colección nueva incluyen `M/Services/ExpenseStore.cs:51-81`, `M/Services/JournalStore.cs:58-60` y `M/Services/JournalStore.cs:231-248`, `M/Services/JournalStore.FreeEntries.cs:10-35`, `M/Services/TripDocumentStore.cs:47-68`, `M/Services/ReservationDocumentLinkStore.cs:21-32` y `M/Services/OfflineMutationQueueService.cs:215-218`. El cifrado autenticado y el cambio atómico de archivo protegen otros fallos.

**Corrección mínima.** Distinguir ausente, válido, ilegible y cancelado. Si se reconoce el sobre, un fallo de autenticación impide importar como formato antiguo. Validar explícitamente los campos antiguos y separar lectura de creación de clave. Bloquear la sobrescritura de datos personales ilegibles, preservar el original y ofrecer recuperación. La caché regenerable sí puede volver a descargarse.

**Aceptación.** Ensayar clave temporalmente inaccesible, etiqueta inválida, lectura cancelada y formato antiguo válido. Tras intentar otro guardado y reabrir, comprobar bytes originales y mutaciones pendientes. Probar también el primer uso sin archivo. El doble de `TM/FreeMapStoreTestDependencies.cs:95-126` no ejecuta este lector.

#### DAT-02 · El idioma cambia la ubicación de los enlaces personales
**Media · P2 · confianza alta · M · estático**

`M/Pages/ScheduleItemDetailPage.xaml:159-177` y `M/ViewModels/ScheduleItemDetailViewModel.cs:166-225` vinculan archivos. `M/Services/ReservationDocumentLinkStore.cs:9-32` y `M/Services/ReservationDocumentLinkStore.cs:36-57` usan `document-links-` con usuario y viaje. `GetPath` en `M/Services/OfflineCacheService.cs:205-225` asigna a ese prefijo el idioma, a diferencia del índice de `M/Services/TripDocumentStore.cs:27-34`. Afecta también a `M/ViewModels/ScheduleViewModel.cs:392-400` y `M/Pages/TomorrowOverviewPage.cs:137-151`.

**Impacto y cambio.** Tras guardar en ES y abrir en EN desaparece el vínculo. El documento sigue existiendo. Migrar las copias localizadas a una clave neutral por usuario y viaje con `M/Services/OfflineCacheService.cs:130-160`, siguiendo `M/Services/TripPreparationOrganizerStore.cs:70-96`. Resolver conflictos y eliminaciones antes de retirar copias. Hacerlo después de DAT-01.

**Aceptación.** Vincular, cambiar idioma, reiniciar, quitar el vínculo y volver al idioma inicial. Sin resurrección, duplicados ni cruce a otro viaje. Incluir dos copias previas incompatibles.

#### ACC-01 · La lista de rutas Free corta diario y gastos antes de autorizarlos
**Alta · P1 · confianza alta en el bloqueo, media en el alcance de producto · M · reproducido en middleware**

`A/Services/AccessGrantPolicy.cs:34-41` también asigna `FreeMapPreview` a pruebas con viaje. `A/Program.cs:275-279` instala `A/Middleware/FreePreviewSessionGuardMiddleware.cs:8-77`. La sonda con sesión Free y viaje recibió 403 para los GET de `journal`, `journal/free-entries` y `expenses` del propio viaje. La petición de `preparation` alcanzó el delegado testigo. Los PUT básicos de las tres familias tampoco están permitidos.

`A/Controllers/JournalController.cs:8-29`, `A/Controllers/JournalFreeEntriesController.cs:8-31` y `A/Controllers/ExpensesController.cs:8-43` tienen sus propias comprobaciones en `A/Services/JournalService.cs:11-45` y `A/Services/ExpenseService.cs:11-28`. `docs/FUNCTIONAL.md:129-149` diferencia registro básico, sincronización y funciones de pago. `TA/ExpenseServiceTests.cs:14-23` y `TA/JournalServiceTests.cs:14-25` ejercitan servicios directamente.

**Impacto y cambio.** Se pueden acumular cambios locales sin sincronizar. Especificar la matriz por operación y estado de prueba. Permitir únicamente las operaciones básicas previstas con viaje vigente propio, manteniendo controles de servicio. Si algún modo es deliberadamente local, indicarlo en la pantalla y evitar enviarlo en bucle. No abrir el prefijo completo ni las funciones premium.

**Aceptación.** HTTP con filtros activos para Free persistente, temporal, sin viaje, caducado, ajeno, Builder, lectura y curado. Verificar GET y PUT por recurso, denegación de desglose y exportación sin pase y vaciado de pendientes autorizados.

#### ACC-02 · Una negativa explícita se pierde al volver a la caché
**Alta · P1 · confianza alta en la rama, media en la duración · M · estático**

- `A/Controllers/MobileController.cs:23-30` puede devolver 401. `M/Services/TravelCompanionApiClient.cs:341-381` con `M/Services/ApiCallResult.cs:22-34` distingue autorización de transporte. `M/Services/MobileSyncStateStore.cs:147-159` conserva el estado local para cualquier resultado fallido de esa vía. Durante activación la app puede seguir mostrando contenido hasta otra comprobación. `M/ViewModels/DocsViewModel.cs:121-130` sí trata la falta de autenticación.
- `M/Pages/ExpensesPanel.cs:240-272` baja `HasPremium` en la instancia tras 403 al exportar. Al reabrir sin red, `M/Pages/ExpensesPanel.cs:82-91` y `M/Pages/ExpensesPanel.cs:126-134` pueden recuperar el libro anterior. `M/Services/ExpenseStore.cs:154-175` y `M/Services/ExpenseStore.cs:253-255` admiten desglose local si aún figura Builder vigente. El servidor revalida en `A/Services/ExpenseService.cs:19-23` y `A/Services/ExpenseService.cs:113-125`. No consta una exportación remota indebida.

**Corrección mínima.** Invalidar el contexto autenticado vigente al confirmar sesión inválida. Persistir la negativa de capacidad o recurso en el ámbito correspondiente hasta nueva verificación positiva. Diferenciar 403 de recurso, 401, desconexión y 5xx. Proteger borradores y descartar respuestas de cuentas antiguas.

**Aceptación.** Probar 403, paso a modo avión, reinicio y desglose. Repetir con 401 en activación y con respuesta de A mientras B está activa. En timeout legítimo conservar contenido permitido. Ampliar `TM/ExpenseStoreTests.cs:229-261`.

### Escrituras, reintentos y compatibilidad

#### ITI-01 · El asistente busca por propietario y fecha sin fijar el viaje de la sesión
**Alta · P1 · confianza alta · M · estático**

`M/ViewModels/TravelChatViewModel.cs:1255-1268` solo envía `ExpectedTripId` en adaptaciones. `S/Dtos/TravelChatDtos.cs:152-169` permite omitirlo. `A/Controllers/AiController.cs:167-203` valida sesión, edición y configuración y entrega solo usuario y petición al servicio. `SaveItineraryItemAsync` en `A/Services/ItineraryService.cs:45-87` escoge el primer viaje publicado del titular que coincide en destino y fechas. No excluye archivados ni restringe al viaje activo. Busca repetición antes de comparar el viaje esperado. `A/Services/ItineraryService.cs:140-145` y `A/Services/ItineraryService.cs:183-209` escriben y recuperan el resultado allí.

**Impacto.** Con dos viajes propios solapados puede guardar en el equivocado o informar un conflicto falso. Si solo el otro cubre la fecha, la elección equivocada es determinista. Se conserva el filtro de propietario. No se ha demostrado una escritura entre usuarios.

**Corrección mínima.** Pasar el ID resuelto por el servidor, comprobar pertenencia, modo, estado, publicación, destino y fecha antes de buscar la mutación. Contrastar el ID opcional del cliente si existe. Reutilizar la restricción por viaje y propietario del editor en `A/Services/TravelerItineraryService.cs:254-269`. Si falta contexto, solicitar selección explícita.

**Aceptación.** Dos viajes propios solapados, fecha válida solo para el inactivo, uno archivado y otro ajeno. Probar ambas rutas históricas, DTO antiguo, viaje esperado distinto y repetición. Verificar reserva, señal y revisión únicamente en el autorizado.

#### ITI-02 · La clave de alta manual dura una pulsación
**Alta · P1 · confianza alta · M · estático**

La traza siguiente es la regresión principal de escritura. La clave exigida por `S/Dtos/ItineraryBuilderDtos.cs:39-61` está en el cuerpo. `M/Services/MobileRetryHandler.cs:13-49` solo reintenta GET, HEAD, OPTIONS o una operación con cabecera de idempotencia.

| Momento | Comportamiento observado en código |
|---|---|
| Guardar | `M/Pages/ItineraryItemEditorPage.xaml:81-86` llama a `SaveAsync`. `M/ViewModels/ViewModelBase.cs:114-143` limita el doble toque mientras está ocupado. `M/ViewModels/ItineraryItemEditorViewModel.cs:528-570` valida título, duración y contexto y genera un GUID nuevo. |
| POST y commit | `M/Services/TravelCompanionApiClient.cs:900-908` envía el POST sin la cabecera. `A/Controllers/TravelerItineraryController.cs:8-13` delega en `A/Services/TravelerItineraryService.cs:25-54`. Hay validación, transacción serializable, bloqueo y búsqueda por viaje, propietario y clave antes de comprobar revisión. En `A/Services/TravelerItineraryService.cs:117-125` se confirma la reserva y se avanza de n a n+1. Índice único en `A/Data/TravelCompanionDbContext.cs:262-263`. |
| Se pierde la respuesta | El servidor ya confirmó. La app conserva el formulario y la revisión n. Cancelar transporte no revierte el commit. Repetir con la misma clave devolvería el resultado previo. |
| Reintento manual | La siguiente pulsación genera otra clave. Si nadie más cambió el viaje, falla la revisión y `A/Controllers/TravelerItineraryController.cs:23-37` responde 409. `M/ViewModels/ItineraryItemEditorViewModel.cs:590-603` recarga agenda y adopta la revisión nueva. No hay duplicado automático en este paso. |
| Otra pulsación | Con una tercera clave puede aparecer solapamiento en `A/Services/TravelerItineraryService.cs:72-78`. Aceptarlo en `M/ViewModels/ItineraryItemEditorViewModel.cs:572-588` permite otra reserva. Dentro de ese diálogo sí se reutiliza la clave. |
| Salir, editar o vencer la sesión | `M/ViewModels/ItineraryItemEditorViewModel.cs:605-635` navega al finalizar. Cancelar la búsqueda de lugares no garantiza cancelar el guardado. `A/Services/TravelerItineraryService.cs:132-149` comprueba revisión de edición sin ese mismo recibo de alta. `A/Controllers/TravelerItineraryController.cs:30-42` distingue conflicto y pago, pero convierte la excepción de acceso en Forbid. El cliente intenta leer el DTO aun ante errores de otro formato. |

**Corrección mínima.** Mantener una clave por alta sin cambios, ligada a cuenta, viaje y formulario. Renovarla tras éxito o edición material. Para reinicios, guardar la intención cifrada antes del envío o reconciliarla explícitamente al reabrir. Distinguir edición de creación, estado HTTP y cuerpo. Evitar navegación tardía al abandonar el editor. No habilitar reintentos automáticos de todos los POST.

**Aceptación.** Con PostgreSQL, descartar la respuesta después del commit y reenviar dos veces, incluso tras reanudar. Debe quedar una reserva con un incremento y sin diálogo falso. Probar además cambio real de contenido, doble toque, cancelación antes y después del commit, edición en otro dispositivo, sesión vencida y cambio de viaje.

### Compras y procesos en segundo plano

#### COM-01 · La recuperación no ejecuta las mismas devoluciones que el receptor
**Alta · P1 · confianza alta · M · estático**

`A/Controllers/StoreNotificationsController.cs:41-60` y `A/Controllers/StoreNotificationsController.cs:73-113` persisten el recibo y tratan revocaciones Apple y anulaciones Google con `RevokeAsync` en `A/Controllers/StoreNotificationsController.cs:144-172`. Tras una caída intermedia, `ProcessBatchAsync` en `A/Services/StoreNotificationProcessingWorker.cs:31-60` llama solo a `ProcessProviderNotificationAsync`. `A/Services/StorePurchaseService.cs:306-328` y `A/Services/StorePurchaseService.cs:362-382` admiten éxito sin evidencia de compra ordinaria o sin aplicar la revocación. En particular, el mensaje Google de anulación no lleva la rama de compra ordinaria que busca el extractor.

**Impacto y cambio.** Si el proveedor no reenvía, el pase puede conservarse. Extraer el tratamiento común de un recibo autenticado para procesamiento inmediato y diferido. Mantener comprobaciones de firma, proveedor, entorno y transacción, con marcador si la anulación llega primero. Corregir antes de sellar como procesado en COM-02.

**Aceptación.** Simular caída después de persistir cada tipo de devolución, reiniciar sin reentrega y verificar revocación o marcador, sesiones y repetición sin efectos adicionales. Probar orden inverso con compra posterior.

#### COM-02 · El reintento de EF separa del contexto los recibos pendientes
**Alta · P1 · confianza alta · M · estático para Npgsql configurado**

En `A/Program.cs:177-190` y `A/Program.cs:225-231` se comparte el contexto del ámbito y se habilitan reintentos. `A/Services/StoreNotificationProcessingWorker.cs:31-60` carga hasta 25 recibos antiguos. `A/Services/StorePurchaseService.cs:306-312` entra en `A/Data/DbExecutionStrategy.cs:9-27`. La estrategia limpia el seguimiento incluso en el primer intento sin transacción exterior. Después se modifican objetos desvinculados y `SaveChangesAsync` no guarda sus marcas, errores ni intentos. El patrón alcanza al controlador en `A/Controllers/StoreNotificationsController.cs:56-60` y `A/Controllers/StoreNotificationsController.cs:112-140` cuando pasa por esa estrategia.

**Impacto y cambio.** Los pendientes antiguos pueden ocupar siempre el lote y no alcanzar el umbral de alerta. El índice de `A/Data/TravelCompanionDbContext.cs:587-590` y la deduplicación por transacción limitan duplicados. No se afirma un segundo cobro. Actualizar por clave y condición de pendiente en un ámbito limpio tras procesar, sin retirar globalmente `Clear`.

**Aceptación.** PostgreSQL con reintentos activos, verificador falso, 26 recibos y dos ciclos. Un éxito sale de la cola, un fallo incrementa exactamente una vez, el último recibo avanza y dos ejecutores no duplican efectos. Incluir COM-01.

#### COM-03 · Android genera un formato que los dos recuperadores no reconocen
**Alta · P1 antes de ventas · confianza alta en el contrato · M · estático**

`M/Platforms/Android/Services/NativeStorePurchaseService.cs:50-55` proporciona una cuenta opaca. `RestoreAsync` y `ToEvidence` en `M/Platforms/Android/Services/NativeStorePurchaseService.cs:69-77` y `M/Platforms/Android/Services/NativeStorePurchaseService.cs:131-139` no la exponen como propiedad raíz. `originalJson` es texto. `M/ViewModels/PaywallViewModel.cs:279-306` y `M/ViewModels/PaywallViewModel.cs:337-377` duplican la búsqueda y detección de entorno de `M/Services/StorePurchaseRecoveryService.cs:32-63` y `M/Services/StorePurchaseRecoveryService.cs:93-129`.

**Escenario y cambio.** Interrupción después de `M/ViewModels/PaywallViewModel.cs:209-214`, sin evidencia local ni pase ya reconocido. Con dos recibos no hay coincidencia. Con uno puede elegirse sin evidencia de pertenencia. `A/Services/StorePurchaseService.cs:196-207` sigue verificando producto y cuenta, por lo que puede fallar la recuperación sin conceder un pase ajeno. Emplear un único lector móvil por formato, incluir la cuenta si está disponible y tolerar representaciones antiguas. No adivinar ante contradicción ni delegar la verificación criptográfica al móvil.

**Aceptación.** Dos recibos saneados en formato real, uno ajeno, uno antiguo, uno sin cuenta y un JWS de prueba. Reanudar desde el arranque y desde la pantalla de compra. Verificar únicamente la intención correcta. La configuración base de `A/appsettings.json:53` deshabilita nuevas ventas, sin demostrar la configuración desplegada.

#### AVI-01 · Un título válido supera la columna de la bandeja de salida
**Alta · P1 · confianza alta · S · estático**

`S/Dtos/ItineraryBuilderDtos.cs:39-60` acepta 160 caracteres. `A/Services/TravelerItineraryService.cs:95-106` permite hora exacta con aviso, elegible según `S/ReservationReminderPolicy.cs:7-13`. `A/Data/TravelCompanionDbContext.cs:297` y `A/Data/TravelCompanionDbContext.cs:508-514` limitan ambos títulos a 160. `W/Services/TravelNotificationScheduler.cs:41-90` y `W/Services/TravelNotificationScheduler.cs:259-264` anteponen texto y guardan todo el lote. Un título ASCII de 160 supera el máximo al añadir cualquiera de los prefijos.

**Impacto y cambio.** PostgreSQL puede rechazar el lote y `W/NotificationWorker.cs:37-53` omite el despacho de ese ciclo. Acotar al componer el aviso respetando grafemas y sin modificar la reserva. Aislar el despacho con un ámbito limpio ante fallo de encolado.

**Aceptación.** Reserva al máximo, otra normal y aviso ya pendiente, todos elegibles. Verificar guardado y avance de cola en PostgreSQL, con emoji en el límite y repetición del ciclo.

#### ADM-01 · La página de reservas exige a la vez cuatro y seis dígitos
**Media · P1 · confianza alta · S · estático**

`A/Pages/Admin/Reservations.cshtml:56-59` y `TripForm.AccessPin` en `A/Pages/Admin/Reservations.cshtml.cs:884-885` piden seis. `OnPostSaveTripAsync` en `A/Pages/Admin/Reservations.cshtml.cs:114-130` rechaza cualquier PIN no vacío cuya longitud difiera de cuatro. El formulario con validación activa rechaza ambas longitudes. `A/Services/TripPlanEditorService.cs:983-992` y `A/Services/TripWorkbookImportService.cs:545-551` piden seis para nuevas altas.

**Corrección mínima y aceptación.** Usar una única regla de emisión en servidor, mantener mensaje y ayuda visual coherentes y permitir edición vacía según el flujo. Probar POST Razor real con antifalsificación, cuatro, seis, vacío, caracteres inválidos, reservado y colisión. Mantener acceso histórico de cuatro o seis en `M/ViewModels/LoginViewModel.cs:52-61`, `A/Controllers/AuthController.cs:62-75` y el tratamiento deliberado de semillas en `A/Data/DatabaseSeeder.cs:49`. `TA/AdminReservationsPageTests.cs:37-55` llama al método directamente.

### Coherencia de sincronización y de interfaz

#### SYN-01 · Se registra una revisión antes de aplicar la agenda
**Media · P2 · confianza alta · M · estático**

`Observe` y `Compare` en `M/Services/MobileSyncCacheEntry.cs:5-30` mantienen una marca de catálogo pendiente, pero comparan la agenda solo con la revisión observada anterior. `M/Services/MobileSyncStateStore.cs:161-185` guarda estado y ETag antes de aplicar cambios. `M/Services/OfflineSyncCoordinator.cs:136-152` acusa catálogo tras aplicarlo. Para agenda, si `M/Services/TravelCompanionApiClient.cs:798-805` devuelve nulo o `M/Services/MobileBootstrapStore.cs:246-256` devuelve falso, se omite el cambio. El siguiente 304 compara el estado consigo mismo.

**Impacto y cambio.** Puede verse agenda anterior hasta otra ruta de refresco. Mantener revisión aplicada o pendiente de agenda por contexto y acusarla solo tras guardar correctamente. Reutilizar la lógica de catálogo.

**Aceptación.** Responder 200 con una versión nueva, fallar la descarga o el reemplazo y devolver 304 después de reiniciar. Debe volver a pedir la agenda sin esperar al vencimiento y dejar de pedirla tras el acuse.

#### SYN-02 · El ETag no cubre todo el estado entregado
**Media · P2 · confianza alta · S · estático**

`GetSyncState` en `A/Controllers/MobileController.cs:95-118` entrega `TrialAccess` y `AccessMode` que no entran directamente en la clave. En `A/Services/FreeTrialAccessService.cs:37-65` cambian precio, moneda, cuotas y disponibilidad sin que deba variar el itinerario. El 304 de `M/Services/MobileSyncStateStore.cs:161-177` prolonga el estado previo. Otros flujos recalculan permisos en servidor, por lo que un contador antiguo no prueba acceso extra.

**Corrección y aceptación.** Versionar el ETag sobre la representación estable completa de ese usuario y viaje, o cubrir con versiones cada dependencia. Cambiar solo el precio, una cuota y el modo por separado. Esperar 200 y DTO actualizado siempre que cambie el contenido, 304 cuando permanezca igual. Extender `TA/MobileSyncStateEndpointTests.cs:27-52`.

#### SYN-03 · El viaje puede figurar preparado sin catálogo
**Media · P1 · confianza alta · S · estático**

`M/Pages/TripFolderPanel.xaml:48-50` y `M/ViewModels/TripPreparationViewModel.cs:96-106`, `M/ViewModels/TripPreparationViewModel.cs:205-211` muestran el resultado. `A/Controllers/MobileController.cs:270-280` y `A/Controllers/MobileController.cs:313-320` permiten agenda válida con `CatalogAvailable=false` durante una caída. `M/Services/MobileBootstrapStore.cs:144-152` rescata lugares solo si existen para el destino. `M/Services/OfflineTripPreparationService.cs:38-46` y `M/Services/OfflineTripPreparationService.cs:72-77` marcan lugares disponibles siempre. `M/Services/OfflineTripManifest.cs:8-12` permite indicar descarga completa, también en `M/ViewModels/ScheduleViewModel.cs:38-50`.

**Impacto y cambio.** Al instalar sin copia previa, el viajero puede irse sin los lugares esperados. Usar disponibilidad explícita, versión y origen de la copia. Separar copia antigua válida, catálogo realmente vacío y catálogo pendiente.

**Aceptación.** Caída con y sin copia, destino cambiado, vacío legítimo y recuperación. Probar servicio y mensaje ES/EN, además del predicado de `TM/OfflinePreparationTests.cs:24-42`.

#### MAP-01 · Una respuesta sin ciudades desactiva el reintento útil
**Media · P2 · confianza alta · S · estático**

`A/Controllers/FreeMapController.cs:18-24` y `A/Services/FreeMapPreviewService.cs:19-35` permiten una lista vacía. `M/Services/FreeMapStore.cs:35-56` y `M/Services/FreeMapStore.cs:93-113` almacenan un resultado no nulo, incluso vacío. `LoadInitialAsync` en `M/ViewModels/FreeMapViewModel.cs:259-290` muestra error en la primera lectura remota, pero en la siguiente acepta la lista guardada y retorna. `M/ViewModels/FreeMapViewModel.cs:387-393` y `M/ViewModels/FreeMapViewModel.cs:409-419` dejan selección vacía. Sin vista previa, `M/ViewModels/FreeMapViewModel.cs:137-141` no revalida. La UI de `M/Pages/FreeMapPage.xaml:202-206` depende del error.

**Corrección y aceptación.** No terminar la carga por una caché sin ciudades. Conservar vacío explícito con acción de actualización. Retirar el filtro inalcanzable de la línea 286 una vez cubierta la rama. Simular vacío, vacío y ciudad al tercer intento en la misma instancia y tras reiniciar. Diferenciar una ciudad válida sin marcadores, cubierta en `TM/FreeMapViewModelTests.cs:63-92`.

#### UI-01 · El evento global de idioma conserva tarjetas de otras sesiones
**Media · P2 · confianza alta · S · estático**

`M/Services/LocalizationResourceManager.cs:10-24` y `M/Services/LocalizationResourceManager.cs:77-78` publican el evento desde una instancia estática. Cada `TravelChatCardViewModel` suscribe su instancia en `M/ViewModels/TravelChatCardViewModel.cs:19-36`. La crean `M/ViewModels/TravelChatViewModel.cs:733`, `M/ViewModels/TravelChatViewModel.DayPlanning.cs:103` y `M/ViewModels/TravelChatViewModel.FreeTime.Options.cs:88`. `ResetForNewSession` en `M/ViewModels/TravelChatViewModel.cs:415-456` limpia colecciones, pero el delegado mantiene vivas las tarjetas y sus datos. No hay prueba de que retenga una página entera.

**Corrección y medida.** Reutilizar la suscripción del VM propietario en `M/ViewModels/TravelChatViewModel.cs:1600-1638` y notificar solo tarjetas vigentes, incluidas opciones. Alternativamente, dar de baja en todas las rutas de eliminación si la propiedad de cada tarjeta es inequívoca.

**Aceptación.** Con referencias débiles y capturas de memoria, crear y cerrar varias conversaciones y cambiar de cuenta. Verificar que se liberan tarjetas antiguas y cada tarjeta activa recibe una actualización ES/EN. Medir objetos vivos antes y después, con igual volumen de conversación.

#### NET-01 · Compartir una petición liga incorrectamente los ciclos de cancelación
**Media · P2 · confianza alta · M · estático**

`A/Program.cs:166-169` registra dos servicios singleton. En `A/Services/GoogleRoutesService.cs:28-60`, `EstimateAsync` enlaza la retirada de la clave al finally del consumidor. Si el último cancela antes de terminar el cálculo, la entrada puede quedar con coordenadas y hora hasta otra petición idéntica o reinicio. El semáforo de tres y el límite de doce segundos acotan trabajo, pero no retiran esa entrada. En `A/Services/GooglePlacesService.cs:33-45`, `A/Services/GooglePlacesService.cs:76-88` y `A/Services/GooglePlacesService.cs:141-162` se captura el token del primer consumidor. `AwaitSharedAsync` en `A/Services/GooglePlacesService.cs:222-240` limpia al completar, pero cancelar el primero puede cortar el resultado de otros.

**Corrección y aceptación.** Dar al trabajo compartido un límite propio, a cada consumidor su espera cancelable y a la finalización la retirada condicional de la misma instancia. Con transporte falso bloqueado, cancelar el primero de dos clientes y obtener el resultado en el otro con una sola llamada. Cancelar todos con claves distintas y medir que entradas y memoria vuelvan al nivel basal tras completarse.

#### TOOL-01 · El banco de pruebas de planificación diaria no compila
**Baja · P2 · confianza alta · S · reproducido, CS0246**

`tools/DayPlanPerformance/DayPlanPerformance.csproj:8-12` enlaza `TA/DayPlanTestWorld.cs:99`, que crea `SyntheticPlaces`, definido en `TA/SyntheticPlaces.cs:5` y ausente de los elementos compilados de la herramienta. Se pierde una vía para medir regresiones aun cuando los tests de API pasan.

**Corrección y aceptación.** Enlazar la fuente de la prueba sintética igual que las otras dos dependencias y añadir compilación aislada al trabajo de rendimiento. Verificar Release desde clon limpio y ejecutar solo con base temporal. El caso de QueryPerformance es distinto y se explica en validación.

#### CI-01 · El trabajo relacional omite la prueba de catálogo separado
**Media · P1 · confianza alta · S · estático en la definición de CI**

`TA/FreeBuilderTrialTests.Places.cs:15-26` declara `FreeBuilderTrialTests.Separate_places_database_changes_are_visible_without_sync_and_saved_travel_survives_withdrawal`. El nombre completo no contiene Postgres. El atributo `PostgresFact` en `TA/PostgresItineraryIdempotencyTests.cs:314-323` omite el caso sin variable de conexión. En la definición versionada, `azure-pipelines.yml:92` ejecuta la suite sin definir esa variable y `azure-pipelines.yml:152-163` la configura solo en el trabajo filtrado por `FullyQualifiedName~Postgres`. El nombre del atributo no forma parte del nombre completo de la prueba.

**Impacto y cambio.** La validación del cambio de catálogo y conservación del viaje guardado puede faltar aun con CI verde. Incluir el caso explícitamente o nombrarlo de forma consistente. Si crece la suite, usar un rasgo de categoría en lugar de depender del nombre. No se consultaron variables externas de Azure.

**Aceptación.** En el trabajo relacional, listar casos y exigir que este nombre aparezca ejecutado y aprobado en el TRX, además de los casos existentes. La ejecución local sin filtro y con PostgreSQL pasó este caso.

## Hipótesis y decisiones que requieren prueba

| ID y valoración | Evidencia y escenario | Impacto, cambio mínimo y prueba de aceptación |
|---|---|---|
| **H-01** · Alta · P1 · confianza media · M | `M/Pages/AccountPage.xaml:75-77` y `M/Pages/AccountPage.xaml:128-140` ofrecen cambiar viaje y salir. `M/ViewModels/AccountViewModel.cs:111-144` espera selección o archivo activo, limpia y llama a `SaveAsync` sin versión de origen. `A/Services/EmailAccountService.cs:235-265` valida propiedad, revoca la sesión, confirma y emite una nueva. `M/Services/AuthSessionService.cs:185-214` captura la invalidación cuando comienza el guardado. | Una respuesta anterior al cierre que llegue después puede volver a publicar sesión y navegar. Capturar versión y titular antes de enviar, comprobarlos antes de limpiar y usar `SaveIfCurrentAsync`. No limpiar una cuenta nueva. Demorar la respuesta hasta salir o entrar como B y comprobar que la sesión anterior no reaparece. Si se pierde toda la respuesta, el token viejo ya revocado exige reautenticación. |
| **H-02** · Alta · P1 · confianza media · M | `A/Services/ItineraryService.cs:19-24` abre la transacción explícita para reemplazos. En `A/Services/ItineraryService.cs:183-209` se incrementa la revisión leída. `A/Models/Trip.cs:21-25` y `A/Data/TravelCompanionDbContext.cs:195-219` no muestran un token de concurrencia de revisión. La unicidad por ID en `A/Data/TravelCompanionDbContext.cs:263` protege la misma mutación. | Dos altas distintas podrían leer n y guardar ambas n+1. Sincronizar dos DbContext en una barrera con PostgreSQL, IDs distintos y mismo viaje. Exigir n+2 o conflicto explícito. Si se confirma, usar `A/Data/TripConcurrencyLock.cs:8-24` antes de releer dentro de la transacción, como el editor. `TA/PostgresItineraryIdempotencyTests.cs:263-304` prueba otra condición. |
| **H-03** · Alta · P1 · confianza media · M | `S/Dtos/UserEntitlementsDto.cs:5-21` lleva vencimientos. `S/ContentAccessPolicy.cs:5-19` y `S/ContentAccessPolicy.cs:30-51` esperan permisos ya filtrados. `M/Services/MobilePayloadNormalizer.cs:91-101`, `M/ViewModels/MapViewModel.cs:584-586` y `M/ViewModels/MapViewModel.cs:781-787`, `M/ViewModels/TravelChatViewModel.cs:1035-1041` y `M/ViewModels/TravelChatViewModel.cs:1478-1490` pueden usar permisos guardados. | Verificar si un paquete vencido mientras el login sigue válido permite mostrar contenido local. El detalle en línea sí reacciona a negativas en `M/ViewModels/RecommendationDetailViewModel.cs:101-113`. Reutilizar filtrado por instante de `S/CalendarExchange.cs:24-45` si se confirma. Probar vencimiento sin red, otro permiso válido, DTO antiguo, titular distinto y reserva propia. |
| **H-04** · Media · P2 · confianza media · S | `A/Services/RecommendationAccessQuery.cs:14-27` incluye con suscripción de destino una recomendación Paid sin paquetes. `S/ContentAccessPolicy.cs:30-51` la rechaza al evaluar el detalle. Consumidores en `A/Controllers/MobileController.cs:750`, `A/Controllers/MobileController.cs:782-789`, `A/Controllers/PlacesController.cs:112` y `A/Services/TodayRecommendationService.cs:80`, `A/Services/TodayRecommendationService.cs:305`. | Diferencia de predicados cierta, presencia de esa combinación en el catálogo sin confirmar. Definir si se prohíbe al importar o acordar una semántica común. Probar listado, detalle, guardado y feedback en matriz Free, Paid, Subscription, AdminOnly con y sin paquete. Mantener el filtro SQL traducible. |
| **H-05** · Alta · P1 · confianza media · M | `M/Services/MobileBootstrapStore.cs:246-272` y `M/Services/MobileBootstrapStore.cs:308-368` encolan `ScheduleUpdated` en UI. `ClearUserCacheAsync` en `M/Services/MobileBootstrapStore.cs:377-387` puede limpiar la fecha antes de ejecutar el delegado. `M/ViewModels/ScheduleViewModel.cs:2105-2115` recibe la agenda. | Puede leerse una fecha nula o publicarse agenda anterior tras cambio de usuario o viaje. Capturar fecha y versión y volver a validar dentro del delegado. Demorar el dispatcher, cerrar o seleccionar otro viaje y liberar la cola. Verificar cero excepciones y ninguna emisión obsoleta. |
| **H-06** · Media · P2 · confianza media · M | `A/Services/YukuTripSyncService.cs:75-83` y `A/Services/YukuTripSyncService.cs:121-124` guardan versiones. `A/Services/YukuTripJson.cs:119-133` y `A/Pages/Admin/YukuTripImport.cshtml.cs:19-34` permiten contenido de viaje y códigos autorizados. `A/Services/EmailAccountService.cs:316-369` y `A/Services/EmailAccountService.cs:386-412` archivan el viaje al borrar la cuenta. `A/Data/TravelCompanionDbContext.cs:755-761` configura cascada al borrar físicamente. | El historial puede sobrevivir a la baja. Acordar qué contenido debe permanecer, sin deducir una obligación legal. Si no hace falta el detalle, preservar versión y marca que impiden republicar, anonimizar el resto. Probar baja, acceso denegado y reenvío de una versión anterior con datos sintéticos. |

## Mejoras opcionales y simplificación

Cada fila incluye un caso real, alcance y criterio de descarte. Las medidas propuestas son experimentos pendientes. El tiempo de ejecución de una suite no mide latencia del producto.

| ID y valoración | Evidencia y coste actual | Corrección mínima, medida y aceptación |
|---|---|---|
| **M-01** · Baja · P2 · confianza alta · S | `A/Services/UserEntitlementProjection.cs:8-35`, `Map`, ya lo usan `A/Controllers/MobileController.cs:677-693`, `A/Controllers/UsersController.cs:174-184`, `A/Services/TravelRecommendationPlanningService.cs:271-279` y `A/Services/TodayRecommendationService.cs:820-828`. Se vuelve a construir en `A/Controllers/PlacesController.cs:91-110`, `A/Services/ItineraryService.cs:225-263` y `A/Services/TravelAssistantFeedbackService.cs:95-136`. | Sustituir solo el mapeo, filtrar activos una vez y mantener el orden y las reglas de cada consumidor. Probar JSON, nulos, expiración y decisiones con `TA/EntitlementMappingCharacterizationTests.cs:45-67`. Extraer además la consulta idéntica de destino de `A/Controllers/PlacesController.cs:50-63` y `A/Controllers/PlacesController.cs:77-90` a un método privado. Sin repositorio genérico. |
| **M-02** · Media · P2 · confianza alta · S | `IsOpenDuring` tiene 32 líneas significativas iguales en `A/Services/DeterministicRecommendationRanker.cs:311-347` y `A/Services/TravelRecommendationPlanningService.cs:793-829`. El segundo comprueba vacío antes. El ranking y la selección por franja tienen consecuencias distintas ante horario desconocido. | Una función interna pura en API para rangos normalizados. Mantener en cada consumidor la política de dato ausente. Comparar ranking y elegibilidad con vacío, texto inválido, turnos separados, límites y cruce de medianoche. Descartar una librería nueva. |
| **M-03** · Media · P2 · confianza alta en diferencias · M | `S/Dtos/TripScheduleDto.cs:55-56`, `S/CalendarExchange.cs:100-104` y `S/CalendarExchange.cs:234`, `M/ViewModels/ScheduleTodaySectionViewModel.cs:411-430` infieren franjas con cortes 05, 12, 15 y 20. `M/ViewModels/ItineraryItemEditorViewModel.cs:225-231` y `M/ViewModels/ItineraryItemEditorViewModel.cs:544-563` eligen noche a las 19 y convierten etiquetas ES a claves. `A/Services/TripPlanEditorModels.cs:5-22` define bloques editoriales desde 09, 12, 14:30 y 18:30. Los usan `A/Services/ItineraryService.cs:111-115`, `A/Services/TripWorkbookImportService.cs:341` y `A/Services/TripPlanEditorService.cs:658`. | A las 19:30 puede cambiar la sección. Acordar una función Shared para inferencia sin clave, seleccionar por clave e internacionalizar la etiqueta. No reinterpretar claves explícitas, horarios editoriales ni datos históricos sin decisión funcional. Probar 04:59, 14:45, 18:45, 19:30 y 20:00 ES/EN con importación y edición. |
| **M-04** · Baja · P3 · confianza alta · S | Distancia esférica en `S/ScheduleReviewAnalyzer.cs:292-302`, `A/Controllers/RecommendationsController.cs:122-136`, `A/Services/DeterministicRecommendationRanker.cs:368-386`, `A/Services/FreeMapPreviewService.cs:142-157`, `A/Services/TodayRecommendationService.cs:806-818`, `A/Services/TravelChatService.DayPlanning.cs:543-549`, `M/Services/StraightLineDistanceCache.cs:19`, `M/ViewModels/MapViewModel.cs:791-809` y `M/ViewModels/ScheduleViewModel.cs:1760-1773`. Hay variantes numéricas y redondeos deliberados. | Si vuelven a cambiar, compartir solo el cálculo bruto compatible. Conservar cachés, unidades, umbrales, precisión y desempates por consumidor. `TA/DistancePolicyCharacterizationTests.cs:14-37` distingue 111,195 de 111,19. Probar polos, antimeridiano, mismo punto y antípodas. Descartar la extracción si altera selecciones. |
| **M-05** · Baja · P2 · confianza alta · S | `A/Pages/Admin/BuilderAccess.cshtml.cs:100-108`, `GenerateUniquePinAsync`, carga concesiones activas en una variable sin lecturas. `A/Services/AccessPinAvailability.cs:10-23` consulta viajes, borradores y concesiones y verifica hashes. La carga inicial agrega SQL y seguimiento. | Eliminar solo la primera materialización. Contar comandos antes y después con un intento exitoso. Exigir una consulta menos e idéntico rechazo de PIN reservado, usado o pendiente. Medir aparte tiempo de verificación con N y 2N hashes. Preservar el verificador y las reglas de colisión. |
| **M-06** · Baja · P3 · confianza media · S | `M/ViewModels/ScheduleViewModel.cs:78`, `M/ViewModels/ScheduleViewModel.cs:159-163`, `M/ViewModels/ScheduleViewModel.cs:477`, `M/ViewModels/ScheduleViewModel.cs:885`, `M/ViewModels/ScheduleViewModel.cs:1258-1273`, `M/ViewModels/ScheduleViewModel.cs:1345` y `M/ViewModels/ScheduleViewModel.cs:1386-1388` mantienen `SelectedTimelineItems`. Solo se encontraron lecturas del recuento en telemetría. `M/Pages/SchedulePage.xaml:291` consume `TodaySections`. | Medir asignaciones al cambiar de día. Tras verificar bindings dinámicos y consumidores externos, sustituir por el recuento de elementos y revisar `M/ViewModels/ScheduleTimelineItemViewModel.cs:6-40`. Exigir mismas secciones y métricas. Si existe consumidor externo, conservar la propiedad. |
| **M-07** · Media · P2 · confianza alta en consultas · M | `W/Services/TravelNotificationScheduler.cs:28-65` materializa ventana y hace `AnyAsync` por aviso candidato. `W/Services/TravelNotificationScheduler.cs:106-146` limita el lote y agrupa dispositivos, pero consulta reserva por aviso. `W/Services/TravelNotificationScheduler.cs:163-185` considera enviado el simulacro. | Con interceptor, medir SQL por ciclo, duración y memoria con N y 2N candidatos. Precargar claves y reservas por lote si el coste crece, conservando dueño, archivo, horario, elegibilidad e índice. Antes de push real, diferenciar simulación y entrega y ensayar dos réplicas con emisor falso. Una fila única no garantiza un solo envío. |
| **M-08** · Media · P2 · confianza alta en el recorrido · M | `A/Controllers/MobileController.cs:83-118` puede calcular versión remota antes del 304. `A/Services/SupabasePlaceSource.cs:26-87` mantiene instantánea por petición. `A/Services/PlaceCatalog.cs:17-24` ordena y calcula huella. `A/Controllers/PlacesController.cs:111-182` combina y puntúa antes de recortar. `M/ViewModels/MapViewModel.cs:347-384` y `M/ViewModels/MapViewModel.cs:459-498` usan `M/Services/TravelCompanionApiClient.cs:714-720`. | Un 304 ahorra respuesta al móvil, pero puede haber lectura completa de origen. Medir bytes, filas, asignaciones y p95 en frío y 304 con N y 2N lugares sintéticos. Primero usar conjunto para pertenencia repetida y evaluar paginado ya disponible en `M/Services/TravelCompanionApiClient.cs:950-952`. Exigir mismo orden y retirada inmediata de contenido. Descartar caché global sin invalidación fiable. |
| **M-09** · Media · P2 · confianza alta en el bloqueo · M | `SaveSettingsAsync` en `A/Services/ExpenseService.cs:78-109` toma el bloqueo del viaje y espera tarifas por gasto. `A/Services/ExpenseRateService.cs:15-35` amortigua repeticiones por par y fecha. `A/Program.cs:161-165` limita cada llamada a cinco segundos. | Medir tiempo bajo bloqueo y p95 de una escritura concurrente, con tarifas calientes y frías, fechas repetidas y distintas. Agrupar solicitudes por clave. Solo si compensa, obtenerlas antes de bloquear y revalidar revisiones y conjunto dentro de la transacción. Probar cambio concurrente y fallo parcial sin conversión a medias. |
| **M-10** · Media · P2 · confianza alta · M | `M/Services/JournalMedia.cs:7-31` limita el selector a 2048 px, pero fuera de Android devuelve los mismos bytes en los dos campos. `M/Platforms/Android/JournalMedia.Android.cs:5-35` sí reduce a 512. `M/Services/JournalStore.cs:361-366`, `M/Services/JournalStore.DraftPhotos.cs:10-27` y `M/Services/JournalStore.cs:425-451` guardan ambas cargas cifradas. | En iOS, Mac y Windows medir bytes persistidos, memoria máxima y p95 al mostrar miniaturas con imágenes sintéticas mayores de 512 px. Crear miniatura nativa para fotos nuevas si mejora, sin reescribir originales. Verificar orientación, privacidad, lectura antigua, desplazamiento y cancelación. Conservar virtualización de `M/Pages/JournalPage.xaml:32-79` y `M/ViewModels/JournalViewModel.cs:198-240`. |
| **M-11** · Media · P2 · confianza alta en lecturas · S | `M/Pages/TomorrowOverviewPage.cs:137-152` vuelve a consultar enlaces e integridad antes de deduplicar. `M/Services/ReservationDocumentLinkStore.cs:9-18` lee la lista y `M/Services/TripDocumentStore.cs:152-158` abre contenido para validarlo. | Leer enlaces una vez y validar por ID único en esa carga. Medir lecturas, bytes descifrados y p95 con reservas que comparten archivo y con adjuntos diferentes. Verificar que un archivo corrupto siga marcado y un cambio de contexto cancele el resultado. |

### Antes y después de las simplificaciones

Pseudocódigo de alcance local. Las reglas de autorización siguen perteneciendo al servidor.

| Caso | Antes | Después propuesto | Límite |
|---|---|---|---|
| M-01 | `new UserEntitlementsDto(user.Id, …, active.Select(…).ToList())` en tres rutas | `UserEntitlementProjection.Map(user, active)` | Filtrar por vigencia una vez antes de mapear. Probar orden de colecciones y contenido del DTO. |
| M-02 | Dos bucles de división, parseo y cruce de medianoche | `OpeningHours.ContainsVisit(hours, start, end)` | Decidir fuera qué hacer si no hay información. |
| ITI-02 | `new Request(…, Guid.NewGuid(), …)` en cada intento | `new Request(…, pending.KeyFor(scope, draft), …)` | Reutilizar la intención solo si coincide el contenido. No agrupar dos altas intencionadas iguales. |
| COM-03 | Dos funciones `EvidenceMatches` y dos `DetectEnvironment` con conocimiento del formato nativo | `reader.TryRead(provider, evidence, out metadata)` | Un único lector de metadatos. El backend sigue validando la compra. |
| M-05 y M-06 | Cargar concesiones sin leerlas y crear filas de agenda para consultar su recuento | Consultar disponibilidad directamente y registrar `selectedItems.Count` si el tipo lo permite | Revisar bindings indirectos antes de retirar una propiedad pública. |

### Riesgo de mantenimiento

- **Seguro y acotado.** M-05 tras comprobar el recuento de comandos. Las líneas 265-270 y 286 de `M/ViewModels/FreeMapViewModel.cs:265-290` y las ramas equivalentes de `M/ViewModels/FreeMapViewModel.cs:315-339` muestran dos filtros de excepción que requieren una copia no nula después de haber retornado al encontrarla. Retirarlos con MAP-01.
- **Probablemente seguro.** M-01 y M-02 con pruebas de caracterización. Otro bloque de 27 líneas significativas iguales aparece en `M/Services/MobileDiscoverStore.cs:213-245` y `M/Services/MobileBootstrapStore.cs:397-429`. Son reutilizables la normalización de destino y la comparación de ámbito. Mantener por separado generaciones, invalidación y escritura de cada almacén mientras sus ciclos sean independientes.
- **Requiere revisión.** M-03, M-04 y M-06 afectan semántica, redondeo o superficie pública. Igualdad textual o ausencia de llamadas directas no bastan para retirar un contrato. Las proyecciones similares de paquetes en `A/Controllers/PackagesController.cs:59-78` y `A/Controllers/MobileController.cs:656-675` merecen una prueba de paridad antes de modificar expresiones que EF debe traducir.
- **Conservar.** Las comprobaciones móviles de formularios, sesión y permisos ayudan al usuario. Mantener validación y autorización independientes en servidor, migraciones históricas, DTO opcionales, lectores de pendientes antiguos y código de plataforma que responde a diferencias nativas. No eliminar rutas descubiertas por Razor, Shell, DI, serialización, reflexión o generadores.

## Recorridos de integración y controles efectivos

### Inicio de sesión, activación y salida

1. `M/Pages/LoginPage.xaml` y `M/ViewModels/LoginViewModel.cs:47-87` validan la entrada y eligen destino. `M/Services/TravelCompanionApiClient.cs:85-101` envía el identificador de instalación y la capacidad de Free persistente. El identificador de instalación en preferencias no es el bearer. `A/Controllers/AuthController.cs:62-110` limita frecuencia y decide según credencial y concesión. `A/Services/FreePreviewAccountService.cs:17-46` y `A/Services/FreePreviewAccountService.cs:88-113` distinguen clientes compatibles de los anteriores. Mantener una prueba de petición sin esa capacidad.
2. `A/Services/UserSessionService.cs:12-39` y `A/Services/UserSessionService.cs:225-238` generan un token aleatorio de 32 bytes y persisten su hash. `A/Services/UserSessionService.cs:79-146` verifica revocación y vencimiento, revisa concesión Builder y puede degradar a solo lectura. `A/Services/TravelerAccessService.cs:13-64` deriva capacidades. `M/Services/AuthSessionService.cs:185-214` guarda con control de versión y `M/Services/AuthSessionService.cs:281-301` valida la clave al leer de SecureStorage. La vigencia del login no garantiza la de cada paquete.
3. `M/AppShell.xaml.cs:55-81` usa el estado y la ruta de desbloqueo local. `M/App.xaml.cs:27-60` inicia sincronización y recordatorios. `Activated` lanza sincronización y recuperación de compras. `Resumed` registra el evento. `M/Services/OfflineSyncCoordinator.cs:24-44` evita solapamiento, pero descarta una solicitud concurrente si ya trabaja. Comprobar una activación posterior a pérdida de red, sin asumir que cada disparo termina en una nueva petición.
4. `M/Services/SessionLogoutService.cs:70-112` limpia cachés, vistas previas y servicios que implementan reinicio. Conservar la separación de borradores personales. Probar H-01 también con la respuesta de `M/ViewModels/AccountViewModel.cs:149-175`, que transfiere diario y gastos de una cuenta vinculada antes de guardar sesión. No publicar datos o navegar si el contexto cambió.

| Modo | Control que se debe preservar | Caso pendiente |
|---|---|---|
| Sin sesión o expirada | Rechazo de bearer ausente, revocado o vencido. No usar la cookie de Admin para inferir identidad móvil. | Activación con caché vigente y 401, CTA-03 y ACC-02. |
| Free sin viaje y Free con viaje | Capacidades de prueba, configuración del viaje y middleware. | ACC-01, incluyendo prueba caducada y Free persistente. |
| Builder y BuilderReadOnly | Degradación al vencer la concesión aplicable. La lectura no habilita edición. | Edición y desglose durante la transición, H-03. |
| Curado y titular con varios viajes | Comprobación de pertenencia. `A/Controllers/TripsController.cs:22-53` exige publicación y dueño salvo administrador. | Diferenciar lectura de otro viaje propio permitida por esa ruta de escritura ligada al viaje seleccionado, ITI-01. |
| Admin | `A/Program.cs:42-44` y `A/Program.cs:132-149` protegen la carpeta por rol. Cookie HttpOnly, SameSite Strict, Secure según la solicitud, ocho horas sin renovación deslizante. `A/Pages/Login.cshtml.cs:14-64` limita frecuencia y compara en tiempo constante. | En preproducción, comprobar HTTPS y cabeceras reenviadas, cookie Secure detrás del proxy, antifalsificación, rol y cierre. `A/Program.cs:346-362` rechaza credenciales de desarrollo en producción. |

### Gastos y diario frente a una respuesta perdida

`M/Pages/ExpenseEditorPage.cs:151-179` implementa el guardado en la página, sin VM intermedio. Protege doble toque y cierre. `M/Services/ExpenseStore.cs:19-24` y `M/Services/ExpenseStore.cs:60-82` ligan usuario, viaje y versión, validan `S/ExpensePolicy.cs:24-35` y persisten una petición pendiente con ID de mutación. Contrato en `S/Dtos/ExpenseDtos.cs:12-16`.

`M/Services/OfflineSyncCoordinator.cs:54-70` procesa cola anterior, gastos, diario, versiones y favoritos. `M/Services/ExpenseStore.cs:102-176` llama a `M/Services/TravelCompanionApiClient.Expenses.cs:16-23`. El PUT no recibe la política general de reintento sin clave en cabecera. `A/Controllers/ExpensesController.cs:11-25` delega en `A/Services/ExpenseService.cs:39-76`. Valida entrada, autoriza, inicia transacción, bloquea, reautoriza y busca por ámbito. Reconoce la última mutación antes de comparar revisiones.

**Si se pierde el acuse**, el pendiente sin editar conserva la clave y la siguiente sincronización devuelve el gasto sin otro incremento. Si otra mutación lo sustituyó, la revisión anterior puede dar 409. `M/Services/ExpenseStore.cs:224-250` marca conflicto, preserva ediciones más recientes o pide corrección ante 400. La cancelación antes del acuse deja trabajo pendiente. Un 401 requiere recuperar identidad. Un 403 Free requiere resolver ACC-01. La secuencia debe probarse con cierre de proceso real y cambio de viaje, además de la concurrencia directa de `TA/PostgresExpenseTests.cs:35-48`.

Diario comparte el ámbito y el coordinador. `M/Services/TravelCompanionApiClient.Journal.cs:9-46` conecta con los dos controladores descritos en ACC-01. El texto confirmado se trata aparte de fotos, portadas y borradores locales. Probar borrado remoto concurrente con borrador local, conservarlo durante conflicto y no recrear una entrada eliminada. Revisar también el CSV temporal de `M/Pages/ExpensesPanel.cs:263-269` al cambiar de cuenta. La ruta fija en caché no prueba lectura por otra aplicación.

### Asistente, planificación y compatibilidad

`M/Pages/TravelChatPage.xaml:352` y `M/Pages/TravelChatPage.xaml.cs:317-322` llevan a `M/ViewModels/TravelChatViewModel.cs:920-938` y `M/ViewModels/TravelChatViewModel.cs:979-998`. El guardado directo de tarjetas de día usa una cola serial en memoria. Otros recorridos abren el editor. `M/ViewModels/TravelChatCardViewModel.cs:57` genera el ID por tarjeta. `M/ViewModels/TravelChatViewModel.cs:1228-1296` lo conserva al enviar. En la acción individual se pasa `CancellationToken.None`. Salir de la pantalla no garantiza que termine la operación.

`M/Services/TravelCompanionApiClient.cs:608-632` envía ID en cuerpo y cabecera. `M/Services/MobileRetryHandler.cs:13-55` permite el intento inicial y hasta tres reintentos ante fallos transitorios, considera Retry-After y respeta cancelación. `M/MauiProgram.cs:79-85` limita el cliente a 20 segundos, por lo que ese máximo no está garantizado. `A/Controllers/AiController.cs:167-203` mantiene dos nombres de ruta. El servidor usa el ID del cuerpo y el índice único por viaje. La misma tarjeta puede recuperar el resultado perdido. No hay garantía equivalente al reconstruir la tarjeta tras reiniciar. La coincidencia por recomendación o título es una segunda regla de producto, cubierta en `TA/TravelChatServiceTests.cs:351-379`.

`EnqueueSaveItineraryItemAsync` en `M/Services/OfflineMutationQueueService.cs:39-92` no mostró llamadas actuales en la búsqueda de C#. `ReplayPendingAsync` en `M/Services/OfflineMutationQueueService.cs:95-209` sigue conectado al coordinador. Conservar las lecturas antiguas y no prometer guardado diferido de todas las tarjetas. Evitar que un cambio de cuenta durante el lote combine token anterior y contexto nuevo.

El conflicto de `A/Services/ItineraryService.cs:83-87` se interpreta por una frase española en `M/ViewModels/TravelChatViewModel.cs:1292-1296`. Para ITI-01 agregar un código estable opcional, conservar el mensaje como compatibilidad transitoria y cubrir viaje y revisión en ES/EN. Como referencia local, `A/Services/DayPlanService.cs:213-248` y `A/Services/DayPlanService.cs:321-334` ya combinan bloqueo, vigencia y recibo vinculado a la selección. Conservar respuestas 410 de `A/Controllers/ThematicRoutesController.cs:6-15` y `A/Controllers/DayProposalsController.cs:6-14`. Probar DTO antiguos sin campos recientes y clientes que ignoran campos nuevos. No se ejecutó una versión móvil anterior.

### Arquitectura y operación

- **Grafo.** Mobile y API referencian Shared. Notifications.Worker referencia API, que a su vez referencia Shared. No se encontró un ciclo de `ProjectReference`. La dependencia del worker arrastra dependencias web y obliga a separar configuración de publicación. Mantenerla mientras compartan modelo, migraciones y despliegue. Extraer un proyecto de persistencia solo si hay evolución independiente o conflictos de publicación medidos. Agregaría ensamblado, registros y coordinación de migraciones.
- **MVVM.** Los VM de pestaña registrados en `M/MauiProgram.cs:129-146` viven más que una página. Conservar sus mecanismos de reinicio. `ScheduleViewModel` combina selección, refresco, preparación y presentación. `TravelChatViewModel` mezcla planificación, navegación y persistencia. La página de gastos maneja UI y coordinación de guardado. Priorizar una operación local comprobable por cambio, como reconciliar un resultado o proyectar una sección. Mover la lógica de la página a un VM solo si se necesita probar estados independientemente de MAUI. Evitar un mediador global que añada otra ruta de eventos y dificultaría comprobar el propietario.
- **Backend.** Predominan servicios scoped y EF por ámbito. `A/Program.cs:151-231` registra clientes HTTP, servicios de aplicación y procesos alojados. Conservar scopes explícitos en workers, y la traducción directa de consultas de EF. `A/Controllers/Pagination.cs:6-45` valida tamaño de 1 a 100 y aplica Count, Skip y Take. Antes de paginar volúmenes grandes, probar límites de página y cálculo de desplazamiento con enteros amplios y exigir orden estable. Un repositorio genérico ocultaría el punto donde se materializa la consulta sin resolver M-07 a M-09.
- **IA y servicios externos.** `A/Services/OpenAiTravelModelClient.cs:32-96` condiciona el proveedor a configuración, pasa cancelación y usa respuesta alternativa ante excepciones. `A/Services/TravelChatService.cs:737-773` tiene otra captura general. Probar cancelación del solicitante por separado de una caída del modelo y evitar trabajo posterior si la petición terminó. `A/Services/OpenAiTravelModelClient.cs:101-123` incluye texto de usuario en el mensaje al modelo cuando está habilitado. Revisar minimización, límites y errores con dobles. No se llamó a proveedores. Para Google, conservar límites, desactivación de loggers HTTP donde está configurada y tratamiento de errores sin cuerpo. NET-01 es un problema del ciclo de la tarea compartida.
- **Observabilidad.** `A/Program.cs:47-70` añade ProblemDetails, identificador de traza y Application Insights. `A/Program.cs:254-268` responde 503 y Retry-After al fallar la fuente de lugares. `A/Program.cs:281-299` distingue salud y disponibilidad de la base principal. La disponibilidad del catálogo externo requiere una señal propia. En móvil, `M/Services/DiagnosticHttpHandler.cs:13-31` usa áreas predefinidas y `M/Services/ClientDiagnostics.cs:50-65` solicita confirmación para compartir. Conservar estos controles y aplicar SEC-03.
- **Seguridad de plataforma.** `M/Services/ApiEndpointResolver.cs:13-40` y `M/Services/ApiEndpointResolver.cs:53-75` restringen HTTP a hosts locales. `M/Platforms/Android/AndroidManifest.xml:3-14` declara red, notificaciones, reinicio, alarmas exactas, ubicación y desbloqueo. `M/Platforms/Android/Resources/xml/network_security_config.xml:3-10` limita excepciones en claro. `M/Services/LocationService.cs:8-74` comprueba permiso, antigüedad y tiempo máximo. Las exclusiones de copia de Android en `M/Platforms/Android/Resources/xml/journal_backup_rules.xml:1-4` y `M/Platforms/Android/Resources/xml/journal_data_extraction_rules.xml:1-5` cubren el diario. Verificar restauración de los demás datos cifrados sin su clave antes de cambiar reglas.
- **Enlaces y notificaciones.** El worker genera una URI de agenda en `W/Services/TravelNotificationScheduler.cs:80`. No se identificó un registro de esquema externo que complete ese recorrido en los manifiestos inspeccionados. `M/Platforms/Android/ReservationNotifications.cs:85-145` y `M/Platforms/Android/ReservationNotifications.cs:165-184` usan intents locales y comprobaciones de reserva y hora. `M/Platforms/Android/MainActivity.cs:24-30` recibe un escenario de revisión. `M/Platforms/Android/ReviewPerformanceRunner.cs:17-25` y `M/Services/ReviewPerformancePolicy.cs:6-18` exigen paquete de revisión, diagnóstico, bucle local, sesión, viaje y ruta. No se considera acceso de producción por el mero extra. Antes de push real verificar apertura en frío, usuario equivocado y sesión vencida.
- **Controles descartados como fallos.** `M/App.xaml.cs:7-23` espera limpieza inicial, pero `M/Services/TripDocumentStore.cs:216-221` termina sin una continuación asincrónica. Medir E/S de arranque, sin afirmar interbloqueo. `M/Pages/FreeMapPage.xaml.cs:66-96` y `M/Pages/MapPage.xaml.cs:103-159` gestionan altas y bajas. No generalizar UI-01 a todas las páginas. Los marcadores bloqueados no traen la recomendación y sus coordenadas forman parte del contrato probado en `TA/FreeMapEndpointTests.cs:58-100`. `A/Services/FreeMapPreviewService.cs:110-125` exige la clave en producción. La firma de Yuku en `A/Controllers/YukuSignedController.cs:20-60` incluye comprobaciones de tiempo, tamaño y HMAC en tiempo constante. No se deduce de ello seguridad del emisor externo.

## Plan de PR pequeños

El orden prioriza daño, probabilidad y dependencias. Los pasos con letras son PR separados. Se pueden llevar en paralelo los que no dependen entre sí. Cada PR incluye las pruebas de aceptación de su ficha.

| Orden | Cambio e IDs | Dependencia y riesgo |
|---|---|---|
| 0 | Contención operativa de SEC-01 y SEC-02. Restringir, rotar y revisar copias. | Inmediata. La rotación y la decisión sobre historial pertenecen a los responsables de infraestructura. |
| 1a / 1b / 1c | CI-01, incluir cobertura relacional. SEC-01, exclusiones y control CI. SEC-02 y SEC-03, quitar datos de los logs y de la vista. | Cambios acotados, sin esperar migración histórica. |
| 2a / 2b | CTA-01 con pruebas de persistencia. CTA-02, decisión local y confirmación de servidor. | Primero servidor. No cambiar el DTO obligatorio. |
| 3a / 3b | CTA-03 y H-01 en pruebas separadas de lectura y respuesta retrasadas. H-05, publicación de agenda condicionada. | Misma política de versión. Riesgo de salida bloqueada o cuenta sobrescrita. |
| 4a / 4b | DAT-01, lector de datos personales. DAT-02, migración de enlaces. | Probar conservación de originales antes de migrar. |
| 5a / 5b | ACC-01, matriz de rutas básicas. ACC-02 y verificación H-03, negativas locales. | Acordar modos de acceso y cubrirlos por HTTP antes de variar permisos. |
| 6a / 6b / 6c | ITI-01, ámbito y código de conflicto. H-02, carrera con dos altas y corrección si corresponde. ITI-02 en PR móvil separado. | Servidor compatible primero. Reutilizar DAT-01 para pendientes durables. |
| 7a / 7b / 7c | COM-01, despachador común. COM-02, acuse persistente. COM-03, lectura Android. | Probar devoluciones antes de hacer definitivo el acuse. Bloquear activación de ventas hasta verificar el ciclo completo. |
| 8a / 8b | ADM-01 y M-05, reglas de emisión. SEC-02, identificación opaca y migración. | Preservar reimportaciones e inicios históricos. No retrasar la contención inicial. |
| 9a / 9b | AVI-01, títulos y aislamiento. NET-01, vida de tareas HTTP. | Independientes. Validar PostgreSQL y transporte falso. |
| 10a / 10b / 10c | SYN-01, acuse de agenda. SYN-02, ETag de servidor. SYN-03 y MAP-01, estados de disponibilidad. | No combinar cambio de versión con eliminación de cachés. |
| 11a / 11b | UI-01, tarjetas. TOOL-01, compilación del banco. | Sin cambios de contrato. |
| 12 | M-01 y H-04 por separado. M-02 a M-04 y M-06, una regla por PR solo con paridad demostrada. H-06 según política. | Posponer cualquier cambio semántico sin decisión de producto. |
| 13 | M-07 a M-11, una medición y un cambio por PR. | Descartar si no mejora la métrica o altera acceso, orden o integridad. |

## Matriz de cobertura

**Profunda** indica que se siguieron implementaciones y consumidores de los recorridos indicados, incluidos controles y pruebas. **Parcial** indica muestreo dirigido. **Inventario** identifica componentes sin evaluación de comportamiento. **Pendiente** indica una validación con impedimento concreto. Una fila profunda no certifica cada método ni sustituye una ejecución nativa.

| Módulo o superficie | Nivel | Qué se comprobó y qué falta |
|---|---|---|
| Solución, proyectos, dependencias, configuración común | Profunda | Inventario de 12 proyectos, grafo de referencias, TFM, paquetes directos, compilación local y CI. Sin consulta externa de avisos de seguridad. |
| MAUI, App, Shell, login, Cuenta, sesión y API HTTP | Profunda | Arranque, aislamiento, salida, consentimiento, navegación, reintentos y reanudación. H-01 y H-05 pendientes de temporización real. |
| MAUI, caché, sincronización, preparación, agenda y detalle | Profunda en lectura y acuse, parcial en UI | DAT-01, DAT-02, ACC-02 y SYN-01 a SYN-03. Hoy, Mañana, carpeta, adjuntos y editor trazados. Sin validación táctil de todas las secciones. |
| MAUI, mapas, búsqueda, recomendaciones, favoritos y localización | Profunda en mapa gratuito, parcial en resto | Incluye cambios locales de pines, selección, imágenes SVG, leyendas y tests ES/EN. No se verificó superposición visual, carga de iconos ni consumo de GPS en hardware. |
| MAUI, asistente, planificación, mejora del día e itinerario | Profunda en guardados, parcial en generación | ITI-01, ITI-02, UI-01, estado en memoria y adaptación. No se agotaron combinaciones editoriales, sugerencias y conversación. |
| MAUI, gastos, diario, documentos, PDF y calendario | Profunda en gastos y persistencia, parcial en medios e intercambio | Repetición, conflictos, libro, fotos, permisos y claves. Sin abrir documentos reales, compartir, capturar foto ni generar un álbum nativo. |
| MAUI, paywall, compras y recuperación | Profunda en recuperación Android, parcial en puente Apple | COM-03, lectura de evidencia y validación backend. Sin cuenta de tienda, recibos reales o compras. |
| MAUI, Platforms, recursos y diagnósticos | Parcial | Android y Windows compilados. Manifiestos, permisos, alarmas, ciclo, configuración y Swift inspeccionados. Estilos, fuentes e imágenes restantes solo inventariados. |
| API, composición, Auth, Account, Users, Trips, guardias | Profunda en sesión y cuenta, parcial en perfiles | CTA-01 y ACC-01 reproducidos. Login, roles, dueño, sesión, permisos, validación y degradación revisados. Sin pruebas de penetración ni inspección de usuarios reales. |
| API, Mobile, FreeMap, Places, Recommendations, Packages, Destinations | Profunda en sync y lugares, parcial en catálogo y listados | ETag, SQL, filtros, consulta, paginado y proyecciones. Origen remoto solo por adaptador y contrato. |
| API, Ai, BuilderTrip, TravelerItinerary, DayPlans, ItineraryRoutes | Profunda en escrituras y control de viaje, parcial en motor | Acceso, bloqueo, revisión, proveedor, repetición y límites. Clasificador, preferencias, recomendaciones y ranking por muestras. Rutas retiradas revisadas por compatibilidad. |
| API, Expenses, Journal, JournalFreeEntries y TripPreparation | Profunda en autorización y gastos, parcial en diario y preparación | Frontera HTTP, servicio, bloqueo, revisión y pruebas. Falta concurrencia cruzada con reinicio móvil. |
| API, StorePurchases, StoreNotifications, TravelPass y Conversion | Profunda en recepción y reproceso, parcial en verificación y métricas | COM-01 a COM-03. Validadores de tienda, OIDC, conciliación y retención por lectura. No se atestigua validez criptográfica externa. |
| API, Yuku, importación de viajes y catálogo | Parcial, profunda en PIN de XLSX | Contratos firmados, límite de cuerpo, versiones, importación y privacidad. Fuente Supabase y emisor externo no presentes como servicios ejecutables en el repositorio. |
| Razor Pages y wwwroot | Parcial | Acceso, Reservations, TripImport, BuilderAccess, editor y controles de formulario. JS validado sintácticamente. Otras páginas de administración, estilos y vistas secundarias solo inventariados. Sin navegador conectado a una API real. |
| EF Core, modelo, migraciones y semillas | Profunda en claves y transacciones citadas, parcial en historial | Aplicación de migraciones en pruebas PostgreSQL. Revisión selectiva de DDL e índices. No se modificaron semillas ni se revisó línea por línea código generado, snapshots o cada migración histórica. |
| Tareas alojadas en API y observabilidad | Parcial | Reproceso, conciliación, sincronización, limpieza y métricas. Sin prueba de varias réplicas ni plataforma de telemetría real. |
| Notifications.Worker y Notifications API | Profunda en scheduler y emisor, parcial en registro de dispositivos | Elegibilidad, despacho, duplicación y logging. Emisor simulado. No existe prueba de entrega push de extremo a extremo. |
| Shared, DTO y políticas | Profunda en acceso, gastos, itinerario, sincronización y avisos | Parcial en análisis de agenda, calendario, ciudades, búsqueda y texto. Demás enums y DTO inventariados y compilados. |
| Tests de API, Mobile y Shared | Ejecución completa de casos disponibles, revisión parcial de fuentes | Se revisaron pruebas de las rutas prioritarias, filtros, dobles y snapshots. Una prueba requiere exportación privada. La suite móvil enlaza fuentes y sustituye integraciones. |
| DevBootstrap y CatalogAdmin | Parcial | Compilados. Inician servicios, configuran ADB o pueden migrar datos. No se ejecutaron. |
| DayPlanReview, DayPlanPerformance y QueryPerformance | Parcial | Compilaciones individuales y dependencias de medición. No se sembraron datos desde herramientas. Dos límites de compilación documentados abajo. |
| Azure Pipelines y GitHub Actions | Parcial | Estructura, filtros, ramas, despliegue y artefactos. Sin ejecución remota. La acción GitHub despierta la API, no ejecuta la suite. |
| Terraform, Docker, Compose y Render | Parcial, profunda en archivos de plan | Formato, validate y exposición local. Sin plan, apply, build Docker, lectura de variables privadas, servicios existentes ni despliegue. |
| Scripts y docs/tools | Parcial | Análisis de sintaxis y tres pruebas sintéticas. Publicación, medición ADB, validación del plan diario, smoke y pruebas de entorno no se ejecutaron contra servicios. |
| Documentación, plantillas, prompts, checklists y metadatos de herramientas | Inventario con lecturas puntuales | AGENTS raíz, API y Mobile, documentación funcional, sincronización, avisos y planes relevantes. No se auditaron como fuentes ejecutables ni se ejecutaron instrucciones guardadas. |
| XLSX, ZIP, outputs, material gráfico y directorios generados | Inventario | Se identificaron libros, exportaciones, paquete de puente y ZIP de webhook. Sin abrir datos personales ni ejecutar SQL empaquetado. Excluidos bin, obj, logs, artefactos previos, cachés de IDE y estados locales ignorados, salvo lo imprescindible para determinar herramientas disponibles. |
| Verificación nativa, proveedores y clientes históricos | Pendiente | Requiere paquetes Apple, Mac y Xcode, dispositivos de revisión, clientes anteriores y dobles o entornos de prueba de proveedores. El alcance local prohíbe usar producción o transferir código. |

### Stack, variantes y entrega

- `TravelCompanion.sln` contiene ocho proyectos de código. API, Shared, Mobile, Notifications.Worker, DevBootstrap, CatalogAdmin, Api.Tests y Shared.Tests. Fuera de la solución están Mobile.Tests, DayPlanPerformance, DayPlanReview/Seed y QueryPerformance. Una compilación de la solución omite parte del alcance. No se encontró `global.json`. `dotnet-tools.json` fija dotnet-ef 10.0.7.
- **Backend real.** ASP.NET Core Web SDK en .NET 10, controladores MVC y Razor Pages, EF Core 10.0.7 con Npgsql 10.0.1 sobre PostgreSQL. El catálogo japonés tiene un origen adicional por `IPlaceSource` y `SupabasePlaceSource` fuera de Testing, registrado en `A/Program.cs:211-215`. ClosedXML 0.105.1, OpenAI 2.10.0, Application Insights 2.23.0, OpenAPI y Data Protection de EF. `A/TravelCompanion.Api.csproj:10-29` fija además System.Security.Cryptography.Xml 10.0.10 para consumidores no web. Se verificó la referencia, sin inferir ausencia de vulnerabilidades.
- **Worker y bibliotecas.** Worker SDK, Hosting 10.0.8 y versiones de EF y Npgsql alineadas. Shared es una única biblioteca net10.0 sin dependencia de MAUI. Los servicios externos reales de catálogo, IA, correo, cambio, mapas, tiendas y entrega de notificaciones no se auditaron más allá de adaptadores, configuración, contratos y dobles.
- **Móvil.** MAUI Controls y Maps 10.0.60, Toolkit.Mvvm 8.4.2, Oscore.Maui.Biometric 2.5.1 y BillingClient 8.0.0 en Android. `M/TravelCompanion.Mobile.csproj:4-42` declara Android desde API 23, iOS y Mac Catalyst desde 15, Windows condicional con mínimo 17763. Tizen está comentado. `M/TravelCompanion.Mobile.csproj:58-70` establece metadatos Release para Android e iOS. Windows y Mac requieren revisar el endpoint para distribución. `M/TravelCompanion.Mobile.csproj:110-138` condiciona el puente StoreKit y las fuentes de iconos Apple. `M/Platforms/iOS/StoreKitBridge/StoreKitBridge.swift:63-115` distingue evidencia, restauración y finalización.
- **Pruebas.** xUnit 2.9.3, Microsoft.NET.Test.Sdk 17.14.1, runner 3.1.4 y Coverlet 6.0.4. API usa WebApplicationFactory, EF InMemory y PostgreSQL. Mobile.Tests declara 85 elementos `Compile Include` para lógica y apoyos seleccionados. Compilar la app real complementa esas pruebas.
- **Entrega.** `azure-pipelines.yml:1-23` configura ramas y .NET 10.0.x. `azure-pipelines.yml:68-104` compila API y worker y ejecuta tres suites. `azure-pipelines.yml:107-171` exige PostgreSQL en un trabajo separado con filtro por nombre. `azure-pipelines.yml:189-220` compila Android e iOS simulador x64. `azure-pipelines.yml:223-295` valida Terraform y empaqueta API, script idempotente y comprobación del modelo. El filtro por nombre deja fuera una prueba relacional (CI-01). `.github/workflows/render-wake.yml:1-29` programa el despertar de Render.
- **Configuración.** `Dockerfile:3-30` publica API en imagen multietapa. Compose usa PostgreSQL 16 en `docker-compose.yml:2-3`. `docker-compose.free.yml:22` habilita migración local al arrancar. `render.yaml:9-21` y `render.free.yaml:9-19` desactivan autodespliegue y migración al inicio, con sondas distintas. `A/Program.cs:305-317` permite migración explícita. Mantenerla separada en producción. `infra/terraform/main.tf:186-234` habilita acceso público de red a PostgreSQL y define reglas de firewall. Revisar valores efectivos bajo control del operador. No se infiere acceso universal. `infra/terraform/main.tf:312-328` exige HTTPS y TLS mínimo en la aplicación.

## Evidencia reproducible y límites

### Línea de base

Rama `main`, commit `ae7f96e71d93812bd15879f568bc8aa825e14914`. Se auditaron las fuentes de trabajo, incluidos archivos fuera del índice. `AUDITORIA.md` no existía al comenzar.

- `rtk git status --short` y `rtk git diff --stat`, contrastados con `git status --short -uall`, `git diff --cached --stat` y diffs dirigidos. Índice con un alta de 28 líneas en `docs/plans/figma-premium-pilot.md`, modificada además fuera del índice. Diff sin preparar de 10 archivos, 131 inserciones y 12 eliminaciones.
- Las otras nueve modificaciones son `M/Localization/AppResources.es.resx`, `M/Localization/AppResources.resx`, `M/Pages/FreeMapPage.xaml`, `M/Pages/FreeMapPage.xaml.cs`, `M/Services/MapPinSelectionStyling.cs`, `M/TravelCompanion.Mobile.csproj`, `M/ViewModels/FreeMapViewModel.cs`, `TM/FreeMapViewModelTests.cs` y `TM/TravelCompanion.Mobile.Tests.csproj`.
- Nueve archivos sin seguimiento. `docs/plans/free-map-pins.md`, un PDF de guía Figma en `outputs/`, `M/Platforms/Android/FreeMapPinIcons.cs`, `M/Platforms/Apple/FreeMapPinIcons.cs`, los cuatro SVG `pin_free`, `pin_free_selected`, `pin_pass` y `pin_pass_selected` en `M/Resources/Images/` y `M/Services/FreeMapPinStyle.cs`.
- Huella inicial de contenido de 1.035 archivos, excluido este informe, `455F032F67B226BFFAFE185C12C9F08796A11032F7BFA2910712B31B4A232214`. Se ordenó `git ls-files --cached --others --exclude-standard` mediante `Sort-Object -Unique`, se obtuvo SHA-256 hexadecimal en mayúsculas de los bytes de cada archivo y se calculó SHA-256 del listado de hashes unido por LF sin salto final. La lista de rutas se comprobó aparte.
- Serena no estaba expuesta como herramienta de símbolos en la sesión. Se usaron búsquedas `rg`, lecturas dirigidas y referencias locales. Para duplicados se recorrieron 608 archivos C# de src, tests y tools, excluyendo Migrations y Designer. Ventanas de diez líneas significativas con al menos 185 caracteres, recorte lateral, omisión de vacíos y comentarios de línea, extensión de coincidencias y revisión de consumidores. Se comprobaron también sin normalizar los dos pares de M-01 indicados como idénticos. El método no detecta toda equivalencia semántica.

### Comandos y resultados locales

Windows, PowerShell 7.7, SDK 10.0.401 y PostgreSQL 17.10 temporal. No se instaló software. Sin feeds remotos, auditoría NuGet en línea, servicios de producción ni entrega de material a terceros. Se utilizó un directorio de compilación exclusivo bajo `artifacts/` para que las pruebas pudieran localizar snapshots de solo lectura por sus ancestros. Se desactivaron telemetría CLI y avisos de workloads para esos procesos. Proxy HTTP y HTTPS apuntado a bucle local sin servicio, con excepción de localhost. Variables de aceptación de snapshots, exportación privada y conexiones existentes sin utilizar. No fue una máquina virtual independiente.

Los comandos siguientes representan las invocaciones con rutas variables. `$out` es el directorio desechable y `$proyecto` cada csproj de la tabla. Para móvil se usó un directorio distinto por destino. El endpoint de compilación fue un bucle local sin API.

```powershell
dotnet --list-sdks
dotnet workload list
$local = @("-p:RestoreSources=$env:USERPROFILE\.nuget\packages", "-p:NuGetAudit=false")
$build = @("--artifacts-path", $out, "--verbosity", "minimal", "-c", "Release", "-p:RunAnalyzers=true", "-p:EnableNETAnalyzers=true")
dotnet build $proyecto @build @local
dotnet test $proyectoDeTests --artifacts-path $out -c Release --no-build --no-restore --verbosity minimal
```

```powershell
$mobile = "src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj"
$shared = "src/TravelCompanion.Shared/TravelCompanion.Shared.csproj"
dotnet restore $mobile --artifacts-path $destino --verbosity minimal "-p:TargetFramework=$tfm" @local
dotnet restore $shared --artifacts-path $destino --verbosity minimal @local
dotnet build $mobile --artifacts-path $destino -c Release -f $tfm --verbosity minimal --no-restore -p:RunAnalyzers=true -p:EnableNETAnalyzers=true -p:TravelCompanionApiBaseUrl=https://127.0.0.1:1 @local
dotnet msbuild $mobile -p:Configuration=Release -p:TargetFramework=net10.0-android -getProperty:PublishTrimmed,TrimMode,RunAOTCompilation,PublishAot,AndroidLinkMode,AndroidEnableProfiledAot,MauiEnableXamlCBindingWithSourceCompilation
```

| Proyecto o verificación | Resultado |
|---|---|
| Shared, API, Notifications.Worker | Release correcto con analizadores, 0 errores y 0 advertencias en los tres. |
| Shared.Tests, Mobile.Tests, Api.Tests | Compilaron sin advertencias. **109, 740 y 607** pruebas aprobadas respectivamente. **1.456 aprobadas, 0 fallidas, 1 omitida**. API enumeró 608 y tardó 1 min 37 s según VSTest. La omitida fue `YukuTripEndpointTests.Local_November_export_preserves_all_visits_and_updates_one_dinner_in_memory` por faltar exportación privada. `TA/BilingualCatalogTests.cs:71-79` retorna sin ejercitar el Excel opcional cuando falta su variable. VSTest lo cuenta entre los aprobados. No se validó ese archivo. |
| MAUI net10.0-android | Release correcto, APK y AAB generados. 206 advertencias XC0025. MSBuild evaluó `PublishTrimmed=true`, `TrimMode=partial`, `AndroidLinkMode=SdkOnly`, `RunAOTCompilation=true` y AOT perfilado activo. `PublishAot` sin valor. No equivale a certificar Native AOT completo. |
| MAUI net10.0-windows10.0.19041.0 | Release y Rebuild correctos. 244 advertencias, 206 XC0025, 36 MVVMTK0045 y 2 CS0169. Revisar compatibilidad de propiedades generadas y campos por plataforma antes de publicar con más recorte. |
| MAUI net10.0-ios y net10.0-maccatalyst | Restore bloqueado, NU1101 para `Microsoft.iOS.Ref.net10.0_26.0` y `Microsoft.MacCatalyst.Ref.net10.0_26.0` en la caché local. Sin host Apple para ejecutar Xcode. `dotnet workload list` no enumeró workloads, aunque había packs suficientes para Android y Windows. |
| DevBootstrap, CatalogAdmin y DayPlanReview/Seed | Compilaron en Release sin advertencias. No se ejecutaron operaciones contra el sistema ni cargas de datos. |
| DayPlanPerformance | Falló con CS0246 en `TA/DayPlanTestWorld.cs:99`, TOOL-01. |
| QueryPerformance | Falló el build directo por clases Baseline ausentes en `tools/QueryPerformance/Program.cs:124`, `tools/QueryPerformance/Program.cs:141-152` y `tools/QueryPerformance/Program.cs:207`. `tools/QueryPerformance/QueryPerformance.csproj:9-12` espera fuentes de `artifacts/query-baseline`. `scripts/measure-query-performance.ps1:2-25` las genera desde otra revisión. Se omitió esa generación de fuentes por la restricción de crear solo el informe. Fallo de precondición, no defecto confirmado de la herramienta. |
| Terraform | `terraform -chdir=infra/terraform fmt -check -recursive` y `terraform -chdir=infra/terraform validate -no-color` salieron con 0 usando proveedores locales. Sin init, plan o apply. |
| JavaScript, PowerShell y Bash | `node --check` para `admin.js`, `trip-create.js` y `trip-planner.js` en wwwroot. `Parser.ParseFile` sobre los 17 PS1 versionados. `bash -n scripts/build-ios-storekit.sh`. Sin errores de sintaxis. |
| Pruebas de analizadores del repositorio | `pwsh -NoLogo -NoProfile -File docs/tools/<prueba>.ps1 -OutputDirectory <subdirectorio-temporal>` para `test-database-operation-analysis`, `test-native-performance-analysis` y `test-native-performance-comparison`. Las tres pasaron con entradas sintéticas y aviso de obsolescencia de NoTypeInformation. No miden la app. |

La prueba relacional usó `initdb` con directorio nuevo en TEMP, UTF-8, locale C y SCRAM, contraseña efímera por canal con nombre restringido al usuario. `pg_ctl` escuchó exclusivamente en 127.0.0.1 y puerto libre. Solo el proceso de pruebas recibió `TRAVELCOMPANION_TEST_POSTGRES` del clúster nuevo. Se detuvo con `pg_ctl -m fast -w stop`. Los intentos iniciales de entrada de contraseña por consola no crearon el clúster. No se reutilizó el PostgreSQL del equipo.

Los intentos exploratorios de sobrescribir las exclusiones de MSBuild y propagar `TargetFrameworks` a Shared provocaron CS0579 y NETSDK1005. Desaparecieron al conservar las exclusiones predeterminadas y restaurar por destino y Shared por separado. Se registran como incidencias del procedimiento. `Directory.Build.props:2-5` desactiva expresamente la compilación XamlC de bindings con Source por la localización indexada. No conviene activar esa opción en bloque para silenciar XC0025. Probar primero idioma, bindings y navegación con `M/Pages/PaywallPage.xaml.cs:7-12` bajo recorte.

### Sondas adicionales sin cambios de código

- **CTA-01.** En PowerShell se cargaron las DLL Release y se invocaron en memoria `CreateDb` y `SeedPurchaseTripAsync` de `TA/CommercePlanningTests.cs:745-773`. Se creó usuario sintético con permiso y correo sin verificar. Se limpió el seguimiento antes de cada operación y de las relecturas. Para verificar se creó un desafío válido equivalente al del test de recuperación, con correo ficticio nuevo. Se compararon DTO, usuario persistido y consumo del desafío. La sonda no llama al transporte de correo ni al controlador HTTP.
- **ACC-01.** Sobre esa clase de fixture se invocó `FreePreviewSessionGuardMiddleware.InvokeAsync` con cuatro contextos GET y delegado testigo que devuelve 204. Resultado 403, 403, 403 y 204 en el orden de la ficha. La última respuesta confirma paso al delegado, no éxito funcional de preparación.
- **DAT-01.** Se cargó la DLL Windows y por reflexión se usaron `JsonOptions` y el record privado del lector para deserializar en memoria un sobre ficticio con campos de cifrado. Repetido tras Rebuild. No se probaron SecureStorage, error de disco ni pérdida efectiva en dispositivo.
- **SEC-01.** `git ls-files -s` y lectura local de metadatos y presencia de campos de las entradas ZIP internas. No se extrajeron planes ni se ejecutaron contra Azure. No se ensayaron credenciales.

### Identificación de artefactos y controles de cierre

SHA-256 de los resultados locales antes de retirar temporales. Las DLL de pruebas identifican la ejecución, sin pretender que una compilación diferente sea idéntica.

| Artefacto | SHA-256 |
|---|---|
| TravelCompanion.Api.dll | `A490DAAE678D11FC26CC4C46C02621D3F49525605718EE678DDF509E86F69371` |
| TravelCompanion.Shared.dll | `6F65CBF792EBF467392C43443161FA2E017F1E396E06A40121F8482FC668D37C` |
| TravelCompanion.Notifications.Worker.dll | `F9CFB0D5CD3C866A61DC6E3CD3A440DB9D54F0959BEEAAF90A92B16B6C392A2B` |
| TravelCompanion.Api.Tests.dll | `EA0BFD8BF687AB767B563833FE2E5BA8169D74754EFE19825466E437520B8A28` |
| TravelCompanion.Mobile.Tests.dll | `6563C20B94F269170463D2C987397E83461C7C3C93B9D0F6C40CCFE5DEFDA981` |
| TravelCompanion.Shared.Tests.dll | `7EA068C4210E139C64DC556412F7223D09B1FC1E091780ED9AAD1DC71391B105` |
| APK Android Release firmado localmente, compilación final por destino | `EA5BEB7647129FCE08DFF3CA72637089914BB0E962DA086705286246A9D7BCCF` |
| TravelCompanion.Mobile.dll Windows Release tras Rebuild | `A6C1376E9F64DB2B0AA9795A1C20233A33E7000B1F7D7020EFEFE3F69D9727F9` |

**Cobertura pendiente.** No se instaló ni abrió una app en el dispositivo. No se modificaron ajustes, ni se usaron biometría o TalkBack. Faltan validación visual y con lector de pantalla, teclado, fuentes ampliadas, textos largos en ES/EN, permiso denegado, alarmas, vínculos en frío, proceso suspendido o destruido, avión y reconexión. Medir en builds de revisión con datos sintéticos, mismo equipo, versión y cantidad de objetos, distinguiendo carga fría de caliente y registrando p50, p95, asignaciones y solicitudes. No hay cifras de mejora ni evidencia de experiencia nativa en esta auditoría.

**Cierre.** Se revisaron las referencias contra los archivos de trabajo. Se contrastaron el estado de Git, los diffs preparados y sin preparar y la huella de los archivos preexistentes. Los temporales aislados de compilación y PostgreSQL se retiraron. El único entregable adicional es este informe, sin cambios de código, configuración o dependencias y sin commit. Los resultados justifican las decisiones concretas descritas. La cobertura sigue siendo parcial.
