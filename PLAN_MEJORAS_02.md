# TravelCompanion · Plan de mejoras 02

**17 de diciembre de 2026 · Integración y primera ronda interna**

El alcance acordado es **demo Free sin registro y viajes con PIN, con datos sintéticos, sin ventas ni envíos reales**. [La app todavía no tiene usuarios reales ni versiones publicadas](AGENTS.md#L5-L9). No se exige migrar clientes inexistentes. Dos instalaciones, varios viajes, reintentos, borradores y sesiones sucesivas de la versión actual sí están en alcance.

### Decisión de integración

**No quedan bloqueos de código para integrar el candidato en el ámbito de acceso actual y empezar la ronda interna acordada.** La rama de trabajo ya es `main`. Pasaron 1.824 pruebas sin fallos, se omitió una por falta de un archivo privado y se probó el arranque con un PostgreSQL nuevo. El índice por sí solo no contiene la entrega. Hay que incluir las 51 altas de código, pruebas y recursos del manifiesto. La publicación pública sigue pendiente. Ver [condiciones de salida](#salida) y [resultados y límites del candidato](IMPLEMENTACION_02.md#integracion-02).

- **Identidad, Cuenta y Administración.** L-63, L-66, L-67 y L-78 dejan de bloquear la integración. Se mantiene la regresión de L-52 a L-61. La demo conserva su identidad técnica por instalación sin exigir PIN ni cuenta personal.
- **Riesgos encontrados al revisar los 36 restantes.** Para la ronda interna se priorizaron la separación de instalaciones y viajes, la conservación de borradores y altas, el respeto de permisos, las escrituras tardías y la privacidad del ensayo. Los resultados se registran por recorrido. Un filtro de pruebas aislado no sustituye a la regresión del conjunto.
- **Infraestructura.** L-64 mantiene una restricción de distribución. Las copias históricas contienen indicios de credenciales. Usar una copia de fuentes sin historia ni artefactos para pruebas internas y no ampliar el acceso al repositorio hasta resolver su vigencia y tratamiento. No se verificó la visibilidad de los remotos.
- **Primera sesión de QA.** L-80 es la prueba de entrada. Continuar con L-79, L-70, L-84, L-89 y L-91. Verificar los avisos locales de L-68, confirmación y reanudación de L-67, alta de L-71 y recuperación de L-69 en dispositivo. Son recorridos de prueba pendientes, no resultados nativos aprobados.

### Prioridades después de L-67 y L-78

De los [50 IDs de origen](VERIFICACION.md#L399-L407), [10 estaban implementados](#listo). Otros cuatro ya tienen evidencia en las entregas segunda a cuarta. Los **36 restantes** se dividen en un caso de infraestructura contenido localmente, ocho controles de esta entrega, cuatro verificaciones nativas prioritarias, siete condiciones de activación, once mejoras posteriores y cinco diferidas. Las 40 filas conservan los IDs, incluidas las cuatro resueltas.

**P0** identifica el riesgo que había que contener para el alcance indicado. **P1** señala la siguiente verificación o condición antes de ampliar alcance. **P2** y **P3** forman el trabajo posterior. Un control que pasa en el candidato deja de bloquear el ámbito probado. La prioridad no indica por sí sola un fallo pendiente.

| Lote e ID | Prioridad | Estado para esta ronda | Acción o decisión |
|---|---|---|---|
| [L-64 · SEC-01](#l-64) | P0 | CONTENIDO | Cuatro planes retirados del índice. Tres con indicios de credenciales. Sigue bloqueada la ampliación de acceso y el uso de esa infraestructura hasta resolver vigencia, historial y copias. |
| [L-62 · NUEVO-01](#l-62) | P0 | CONTROL | Dos instalaciones de la demo reciben identidades técnicas independientes. Se rechazan entradas sin identificador válido. No se pide una cuenta. |
| [L-68 · ACC-01](#l-68) | P0 | CONTROL | Diario y gastos de la demo se conservan localmente sin envíos prohibidos. Preparación solo en un viaje propio vigente. Comprobar el aviso en ES y EN. |
| [L-69 · DAT-01](#l-69) | P0 | CONTROL | Proteger cifrado, cancelación y escrituras posteriores. Comparar originales y comprobar recuperación con la clave correcta. |
| [L-70 · ACC-02](#l-70) | P0 | CONTROL | Respetar una denegación conocida en los consumidores del catálogo y los gastos. Confirmar en dispositivo al reanudar sin red. |
| [L-71 · ITI-02](#l-71) | P0 | CONTROL | Alta con la misma intención después de perder el acuse. Distinguir alta y edición existente. Repetir con cierre real de la app. |
| [L-83 · NUEVO-08](#l-83) | P0 | CONTROL | Comprobar viaje y sesión efectivos en Hoy, detalle, alta y feedback. Repetir con una prueba y un pase del mismo titular. |
| [L-89 · NUEVO-11](#l-89) | P0 | CONTROL | El adjunto, la marca y la compensación respetan el viaje original. Repetir con selector nativo. |
| [L-88 · NUEVO-10](#l-88) | P1 | CONTROL | Errores de IA y SQL probados con marcas sintéticas en un proveedor local. Verificar los destinos reales antes de habilitarlos. |
| [L-79 · H-05](#l-79) | P1 | NATIVO | Despacho diferido cubierto en lógica. Repetir reemplazo, revinculación, salida y recordatorios en interfaz Release. |
| [L-80 · MAP-01](#l-80) | P1 | NATIVO | Primer recorrido de QA. Instalación limpia, Crear viaje, vacío, error y recuperación, permisos y pines. Cierra por plataforma. |
| [L-84 · H-03](#l-84) | P1 | NATIVO | Ratificar la caducidad en pantalla abierta, al reanudar, volver, exportar y reiniciar. Distinguir reservas propias de contenido restringido. |
| [L-91 · EXT-04](#l-91) | P1 | NATIVO | Archivo CSV distinto por operación y limpieza local. Probar entrega diferida, cancelación y permisos con receptor de cada plataforma. |
| [L-65 · SEC-02](#l-65) | P1 | CONDICIONAL | Antes de usar libros reales, separar PIN e identidad y evitar reenviar el archivo en HTML. Usar PIN sintético y alta de prueba. |
| [L-72 · COM-01](#l-72) | P1 | CONDICIONAL | Conciliar devolución y reproceso antes de recibir transacciones comerciales. Probar junto con L-97. |
| [L-73 · COM-03](#l-73) | P1 | CONDICIONAL | Probar recuperación y titularidad de recibos antes de permitir restauraciones de compra. |
| [L-75 · H-06](#l-75) | P1 | CONDICIONAL | Decidir plazos, contenido residual y baja antes de usar datos personales o sincronización real. No ejecutar purgas sobre datos de desarrollo. |
| [L-86 · NUEVO-09](#l-86) | P1 | CONDICIONAL | Antes de cobrar, completar una verificación demorada tras una baja y descartar reactivación. |
| [L-92 · M-07](#l-92) | P1 | CONDICIONAL | Antes de enviar avisos reales, garantizar elegibilidad y entrega única. Dejar la medición de consultas para después. |
| [L-97 · COM-02](#l-97) | P1 | CONDICIONAL | Confirmar el acuse desde otro contexto tras reprocesar notificaciones, junto a L-72. |
| [L-74 · DAT-02](#l-74) | P2 | DESPUÉS | Probar los vínculos de documentos al cambiar de idioma con documentos sintéticos. Priorizar si se pierde una asociación. |
| [L-76 · EXT-01](#l-76) | P2 | DESPUÉS | Usar un código de conflicto estable y mantener pruebas de agenda en los dos idiomas. |
| [L-77 · M-03](#l-77) | P2 | DESPUÉS | Definir qué bloques inferir sin sustituir períodos explícitos. |
| [L-81 · UI-01](#l-81) | P2 | DESPUÉS | Probar el cambio de cuenta con chat abierto. Medir aparte la retención de tarjetas. Si hay efectos cruzados, detener ese flujo. |
| [L-82 · NUEVO-06](#l-82) | P2 | DESPUÉS | Reabrir si reaparece el timeout del catálogo o se habilita contención paralela. Mantener la referencia en serie. |
| [L-85 · H-04](#l-85) | P2 | DESPUÉS | Reproducir con catálogo de salida la discrepancia del contenido de pago sin paquete antes de modificar la regla. |
| [L-87 · EXT-06](#l-87) | P2 | DESPUÉS | Medir cancelación del modelo y trabajo posterior, manteniendo la respuesta alternativa ante fallos recuperables. |
| [L-93 · M-08](#l-93) | P2 | DESPUÉS | Cuantificar el trabajo anterior al 304 en mapa y sincronización. |
| [L-94 · M-09](#l-94) | P2 | DESPUÉS | Medir tarifas lentas y contención de dos escritores antes de mover el cálculo. |
| [L-95 · M-10](#l-95) | P2 | DESPUÉS | Perfilar memoria y latencia de miniaturas en cada plataforma. |
| [L-96 · M-11](#l-96) | P2 | DESPUÉS | Contar lecturas de documentos tras L-69 y L-74 antes de agregar caché. |
| [L-90 · EXT-07](#l-90) | P3 | DIFERIDO | Retomar si aparece un productor real de la cola de agenda o un pendiente alcanzable. |
| [L-98 · M-04](#l-98) | P3 | DIFERIDO | Conservar las variantes de distancia hasta demostrar divergencia. |
| [L-99 · M-06](#l-99) | P3 | DIFERIDO | Mantener la colección de cronología hasta medir presión de memoria. |
| [L-100 · EXT-02](#l-100) | P3 | DIFERIDO | Mantener ciclos separados de Discover y bootstrap mientras difieran. |
| [L-101 · EXT-03](#l-101) | P3 | DIFERIDO | Conservar las proyecciones de paquetes hasta que cambien los contratos. |
| [L-63 · NUEVO-03](#l-63) | — | RESUELTO | El POST de edición ordinaria rechaza la reasignación. Se conserva el PIN del titular válido. |
| [L-66 · CTA-01](#l-66) | — | RESUELTO | Primer vínculo y recuperación probados. El reemplazo de correo verificado sigue deshabilitado. Revocación transaccional. |
| [L-67 · CTA-02](#l-67) | — | RESUELTO | La retirada se guarda en la instalación por titular. Reactivar requiere una nueva decisión explícita confirmada. La propagación entre dispositivos queda fuera. |
| [L-78 · H-01](#l-78) | — | RESUELTO | Se descartan respuestas tardías de Cuenta. Conservar los dos controles de ejecución y la distinción entre resolución e invocación. |

### Mejoras para el siguiente plan de acción

1. **Contratos y coherencia.** L-74, L-76, L-77 y L-85. Decidir primero el comportamiento esperado, con ejemplos de producto.
2. **Estabilidad.** L-81, L-82 y L-87. Separar un fallo reproducible de una optimización. Reabrir de inmediato cualquier caso confirmado de mezcla de datos.
3. **Mediciones.** L-93 a L-96 y la parte de rendimiento de L-92. Aplicar el [protocolo de medición](#mediciones).
4. **Sin intervención inmediata.** L-90 y L-98 a L-101 se retoman ante su disparador. Mantener aparte los siete controles condicionales de importación, baja, comercio y envíos. No activar esas capacidades por haber aprobado una ronda interna.
5. **Ampliaciones detectadas.** Revalidar la prueba por viaje en planificación, chat y configuración del constructor cuando se amplíen los modos del ensayo. La prueba de L-83 se limita a las rutas documentadas. Evaluar conciliación de modificaciones PATCH tras respuesta perdida. La deduplicación persistente de L-71 cubre altas.

**Cómo leer las fichas.** Las secciones siguientes conservan como referencia el diagnóstico y los criterios a/b anteriores a esta entrega. Mandan la tabla superior y la evidencia del [registro de implementación](IMPLEMENTACION_02.md#integracion-02). A, M, S y W indican API, móvil, Shared y worker. TA, TM y TS indican los proyectos de pruebas correspondientes.

<a id="decidir"></a>

## Fichas originales · 16 decisiones

Cada ficha conserva sus criterios originales. Las descripciones de riesgos y opciones en esta sección corresponden al punto de partida. Para el estado actual consultar la tabla superior.

<a id="l-62"></a>

### L-62 · NUEVO-01 · Aislar la demo Free desde la primera instalación

DECIDIR · P1 · esfuerzo M · origen adicional · [VERIFICACION.md#L155](VERIFICACION.md#L155)

**Producto y API.** «Crear viaje» inicia la demo sin exigir cuenta personal. `M/ViewModels/LoginViewModel.cs:45-63` y `M/Services/TravelCompanionApiClient.cs:85-96` generan y reutilizan un identificador local. `S/Dtos/AuthDtos.cs:14-19` y `A/Controllers/AuthController.cs:74-84` permiten omitirlo. `A/Services/FreePreviewAccountService.cs:17-52` usa entonces una identidad técnica común. La [sonda de servicio](VERIFICACION.md#L171) reprodujo una colisión 23505 después de vincular un correo y volver a entrar sin identificador. No se comprobó el resultado HTTP final ni hubo un incidente con usuarios.

**Recomiendo** rechazar en la rama Free un identificador ausente, vacío o inválido con un error de validación controlado antes de crear sesión. Mantener el acceso por PIN personal independiente. Si se precisa entrada sin identificador, emitir una identidad individual aislada. Revisar la semilla de `A/Data/DatabaseSeeder.cs:81-96` y las pruebas de mapa que omiten el campo. La solución puede prescindir de la identidad compartida. El identificador de instalación no acredita titularidad para recuperar datos o comprar. La guardia Free permite rutas de cuenta en `A/Middleware/FreePreviewSessionGuardMiddleware.cs:48-62`, por lo que la API debe garantizar el aislamiento.

- **L-62.a** En TA y PostgreSQL probar HTTP con el cliente actual y dos instalaciones nuevas. Reabrir la misma instalación y verificar aislamiento de ambas. Probar omisión, blanco e inválido solo como entradas negativas de Free, sin sesión compartida, escritura parcial, error interno ni colisión al reiniciar. Mantener el PIN de un viaje válido.
- **L-62.b** Con datos sintéticos verificar vínculo individual, recuperación, código repetido y baja en `A/Controllers/AccountController.cs:12-30,64-69`. Ningún acceso o traslado de datos ajenos ni reutilización del registro común. Revisar los casos de `TA/FreeMapEndpointTests.cs:34,150` junto con L-66. Mantener la demo sin registro.

<a id="l-63"></a>

### L-63 · NUEVO-03 · Definir la transferencia de titular y el ciclo del PIN

DECIDIR · P0 · esfuerzo M · origen adicional · [VERIFICACION.md#L157](VERIFICACION.md#L157)

**Administración, producto y seguridad.** `A/Pages/Admin/Reservations.cshtml:35-37,56-59` permite elegir el usuario. En `Reservations.cshtml.cs:89-158,905-917`, `TripForm` asigna titular y conserva el hash con PIN vacío. `A/Controllers/AuthController.cs:153-190` resuelve al titular actual. Rol Admin y antifalsificación controlan el POST. L-57 comprobó la edición con igual titular en `TA/AdminPinEndpointTests.cs:45-57`. Sigue pendiente demostrar el resultado del cambio A → B por HTTP. Puede ocurrir con los dos primeros viajes de prueba.

**Recomiendo** rechazar el cambio de dueño en la edición corriente hasta disponer de transferencia explícita. Si es imprescindible, autorizarla aparte con rotación obligatoria, invalidación de sesiones vinculadas y tratamiento atómico de borradores y concesiones. `A/Services/AccessPinAvailability.cs:16-21` excluye el viaje editado. Contrastar también sus propios hashes. `A/Services/TripPlanEditorService.cs:308-322` puede volver a publicar el pendiente.

- **L-63.a** Con cookie Admin y antifalsificación, probar POST A → B con PIN vacío, igual al anterior, pendiente y distinto. En la opción de rechazo todo permanece en A. En la de transferencia, el PIN de A y sus sesiones carecen de acceso al viaje de B, incluso tras publicar el borrador. Solo la credencial emitida para B permite ingresar.
- **L-63.b** Probar fallo intermedio, ausencia de rol y edición en blanco del mismo titular. Ninguna transferencia parcial ni recambio involuntario. Conservar L-57 y verificar el inicio de sesión por API leyendo de nuevo la base.

<a id="l-64"></a>

### L-64 · SEC-01 · Determinar la exposición de los planes de infraestructura versionados

DECIDIR · P0 · esfuerzo L · origen pendiente · antes L-20 · [VERIFICACION.md#L116](VERIFICACION.md#L116)

**Responsable autorizado de infraestructura y seguridad.** Git sigue cuatro planes de Terraform. `infra/terraform/main.tf:186-205,235-274` referencia configuración que amerita revisión. Pueden existir recursos de desarrollo aunque no haya usuarios. La presencia de artefactos es comprobable. Se desconoce si contienen credenciales vigentes. Las exclusiones nuevas solo cubren futuras altas.

**Recomiendo** restringir accesos, evaluar o rotar credenciales afectadas y retirar los artefactos del índice mediante actuación autorizada. Decidir por separado si el alcance exige sanear historial, clones y copias. Reescribir la historia implica coordinar todas las réplicas. Este plan no ordena abrir estados, rotar ni ejecutar Terraform.

- **L-64.a** Registrar responsable, alcance, exposición, tratamiento y constancia de invalidación o justificación verificable de vigencia descartada, sin valores sensibles.
- **L-64.b** Verificar en un clon controlado la ausencia de planes y estados seguidos, exclusiones efectivas y resolución documentada de copias e historial. Un diff de exclusiones por sí solo resulta insuficiente.

<a id="l-65"></a>

### L-65 · SEC-02 · Sacar el PIN de la identidad de importación

DECIDIR · P1 · esfuerzo L · origen pendiente · antes L-21 · [VERIFICACION.md#L117](VERIFICACION.md#L117)

**Importaciones, producto y seguridad.** `A/Services/TripWorkbookImportService.cs:176-239,540-551,610-611,1573-1590` y `A/Pages/Admin/TripImport.cshtml:50` mantienen identificadores derivados y el reenvío del libro. La rotación podría duplicar viajes.

**Recomiendo** usar desde el primer libro una referencia estable de origen o, si falta, una clave opaca con correspondencia explícita. Evitar el reenvío del archivo en un campo oculto. La opción mínima es volver a adjuntarlo y comprobar que corresponde a la vista previa. Si se elige un ticket, vincularlo al administrador con custodia privada y caducidad. Probar con datos sintéticos sin presuponer viajes de clientes que migrar. Conservar cualquier dato de desarrollo que deba mantenerse.

- **L-65.a** Con libro sintético, importar, repetir, rotar y volver a importar. Conservar un solo viaje, titular y vínculos, sin derivar ID o correo de la credencial ni incluirla en respuesta, HTML, telemetría o registro.
- **L-65.b** Repetir y simular archivo distinto, otro administrador y fallo intermedio. Probar expiración y consumo único si hay ticket. Rechazar asociaciones ambiguas y conservar trazabilidad sin exponer el libro. Mantener la importación real fuera de uso hasta verificarlo.

<a id="l-66"></a>

### L-66 · CTA-01 · Acordar la prueba de identidad al cambiar correo y la revocación

DECIDIR · P0 · esfuerzo M · origen parcial · antes L-05 · [VERIFICACION.md#L70](VERIFICACION.md#L70)

**Producto, identidad y seguridad. CTA-01.a y CTA-01.b.** `A/Services/EmailAccountService.cs:114-124,182-208` confirma el cambio antes de revocar y emitir sesión con el token de la petición. El OTP al correo nuevo acredita control de ese correo. L-52 conserva la exigencia de reemplazar una contraseña temporal. En ese caso `A/Controllers/AuthController.cs:222-235` admite sustituirla sin la actual. El corte tras confirmar y la prueba de titularidad original siguen abiertos. La pantalla de compra puede pedir el código antes de crear la intención (`M/ViewModels/PaywallViewModel.cs:175-211`). También hay un recorrido independiente en Cuenta.

**Recomiendo** separar el primer vínculo del visitante, la recuperación del correo que ya posee y la sustitución de un correo verificado. Para la sustitución, deshabilitarla hasta contar con reautenticación o confirmación previa y recuperación segura. Asegurar la revocación efectiva aunque se interrumpa la respuesta. Evaluar incluirla en la transacción existente. Conservar L-52 y comprobar el vínculo de dos instalaciones distintas junto con L-62.

- **L-66.a** Probar con dos titulares con y sin viaje, clave temporal, correo nuevo, existente y reservado, código vencido, consumido y doble toque. Tras confirmar, solo viajes de la cuenta verificada. Un OTP consumido se rechaza. Si se perdió el acuse, recuperar con desafío nuevo sin duplicar, mezclar ni devolver el token previo.
- **L-66.b** Cortar antes del commit, entre commit y revocación y antes de emitir la sesión. Exigir reversión previa o cambio confirmado con revocación efectiva y recuperación. Conservar CTA-01.c–e y seguimiento EF para PUT, GET, ingesta con consentimiento y tras retirada, y rechazo sin sesión en `TA/FreeBuilderTrialTests.Account.cs:45-170`.

<a id="l-67"></a>

### L-67 · CTA-02 · Resolver la retirada de consentimiento pendiente

DECIDIR · P1 · esfuerzo M · origen pendiente · antes L-28 · [VERIFICACION.md#L124](VERIFICACION.md#L124)

**Privacidad y móvil.** `M/ViewModels/AccountViewModel.cs:33-62,220-231` retira datos al desmarcar, pero también aplica el resultado de una lectura previa. `M/Services/ProductAnalyticsQueueService.cs:42-76,84-104` puede enviar sin volver a comprobar la negativa pendiente. `A/Services/ProductAnalyticsService.cs:33-43` aplica el consentimiento conocido por el servidor. Una retirada sin red todavía no le llegó.

**Recomiendo** guardar la negativa por usuario hasta acuse y nueva decisión explícita. Alternativa con más coste, versionar el consentimiento entre dispositivos. Coordinar con L-66 y L-78.

- **L-67.a** Demorar el GET de A, retirar sin red, pasar a B, cambiar idioma y reiniciar. Sin reactivación, cruce de eventos ni captura de A.
- **L-67.b** Reconectar y repetir PUT. Verificar negativa en ingesta y cola. Una aceptación posterior expresa solo habilita eventos nuevos del titular correcto.

<a id="l-68"></a>

### L-68 · ACC-01 · Determinar qué sincroniza Free

DECIDIR · P1 · esfuerzo M · origen pendiente · antes L-29 · [VERIFICACION.md#L125](VERIFICACION.md#L125)

**Producto y API.** `A/Services/AccessGrantPolicy.cs:34-41` resuelve el modo. La guardia en `A/Middleware/FreePreviewSessionGuardMiddleware.cs:8-77` admite preparación y excluye las rutas de diario y gastos, cuyos cambios pueden quedar pendientes en `M/Services/JournalStore.cs:149-167` y `M/Services/ExpenseStore.cs:154-175`. Probar el recorrido que se ofrecerá con «Crear viaje».

**Recomiendo** definir la demo mínima antes de abrir nuevas rutas. Si diario y gastos son solo una muestra o se guardan en el dispositivo, indicarlo y evitar encolar envíos que el servidor rechaza. Si se promete sincronización, habilitar exclusivamente las operaciones aprobadas para un viaje propio vigente. Mantener restringidos desglose y exportación. Conservar pendientes generados en el mismo ciclo de uso. La configuración base tiene `PersistentFreePercent = 0` (`A/appsettings.json:29`).

- **L-68.a** Ejecutar GET y PUT por HTTP, incluida la guardia, para diario, entradas, gastos y preparación. Comparar Free temporal, sin viaje, propio, ajeno y archivado. Incluir la modalidad persistente antes de activarla. Una llamada directa al servicio no verifica la guardia.
- **L-68.b** Desconectar, reintentar y cambiar a un plan distinto. Los cambios elegibles convergen, los denegados quedan recuperables y visibles sin bucles ni borrado silencioso.

<a id="l-69"></a>

### L-69 · DAT-01 · Proteger borradores ante fallos de descifrado

DECIDIR · P1 · esfuerzo M · origen pendiente · antes L-27 · [VERIFICACION.md#L123](VERIFICACION.md#L123)

**Móvil y privacidad.** `M/Services/OfflineCacheService.cs:66-121,148-149,319-396` conserva una lectura alternativa tras fallo de descifrado. L-56 permite interrumpir la espera de clave. La sonda reprodujo deserialización ambigua. Falta demostrar si una escritura posterior podría reemplazar un borrador de la versión actual.

**Recomiendo** distinguir ausencia, cancelación, clave temporalmente inaccesible y corrupción. Detener escrituras del ámbito personal afectado y permitir relectura segura. Recargar automáticamente solo datos regenerables. Probar con el almacén real ya enlazado por `tests/TravelCompanion.Mobile.LogoutHarness`. Si el primer lanzamiento solo genera contenido cifrado, evitar interpretar un sobre fallido como contenido en claro.

- **L-69.a** Usar copias sintéticas ES/EN. Con clave incorrecta, cancelación y sobre dañado, leer, intentar guardar, reiniciar y comparar la huella original. Ningún borrador, adjunto o pendiente desaparece.
- **L-69.b** Restablecer la clave correcta y recuperar el contenido. Verificar lecturas localizadas y cambio de cuenta. Solo estudiar conversión de datos de desarrollo si se decide conservarlos. Coordinar con L-70, L-71, L-74 y L-96.

<a id="l-70"></a>

### L-70 · ACC-02 · Aplicar negativas de acceso sin destruir datos

DECIDIR · P1 · esfuerzo M · origen pendiente · antes L-30 · [VERIFICACION.md#L126](VERIFICACION.md#L126)

**Producto, API y móvil.** `M/Services/MobileSyncStateStore.cs:145-214` protege revisiones tras L-55 y mantiene contenido si falla la comprobación. `M/Pages/ExpensesPanel.cs:240-272` limita la interfaz y `M/Services/ExpenseStore.cs:253-255` reevalúa acceso local. En `M/Services/MobileDiscoverStore.cs:34-46,175-182,211-212,234-250` la clave de disco incluye el prefijo de catálogo. Falta comprobar la copia en memoria al cambiar solo permisos con el mismo usuario y viaje. Contrastar con `MobileBootstrapStore.cs:509-535` antes de plantear la extracción de L-100.

**Recomiendo** invalidar de forma duradera la capacidad concreta confirmada como revocada hasta renovación válida. Bloquear todo el viaje premium ante incertidumbre tendría mayor coste de disponibilidad. Precisar señales por recurso con L-78, L-69 y L-83.

- **L-70.a** Distinguir 401 de sesión vigente o antigua, 403 de recurso, suspensión, vencimiento y caída de red. Tras negativa conocida, reiniciar sin red y comprobar que la caché nunca restituye el permiso.
- **L-70.b** Repetir con Discover y bootstrap, otro pase válido y reservas propias. Tras renovación autorizada recuperar solo la capacidad correcta sin pérdida de archivos ni habilitación cruzada. Si se demuestra acceso tras una negativa firme, detener el flujo afectado.

<a id="l-71"></a>

### L-71 · ITI-02 · Conservar la intención de escritura del editor

DECIDIR · P1 · esfuerzo M · origen pendiente · antes L-31 · [VERIFICACION.md#L127](VERIFICACION.md#L127)

**Producto y móvil.** `M/ViewModels/ItineraryItemEditorViewModel.cs:558-619` crea otra clave por intento. Conserva la misma al confirmar un solapamiento. `A/Services/TravelerItineraryService.cs:25-54,117-149` reconoce repeticiones antes de la revisión. L-55 probó dos clientes con la cola, que ya conserva la clave. Falta el cierre del editor manual tras perder el acuse.

**Recomiendo** persistir antes del envío una intención mínima cifrada por cuenta, viaje y contenido hasta acuse. Acordar caducidad, modificación y descarte tras L-69. Alternativa sin persistencia, conciliación explícita de agenda al reabrir. La segunda obliga al usuario a resolver ambigüedades.

- **L-71.a** Doble toque, confirmación de solapamiento, commit con respuesta perdida, cierre, reapertura y reintento deben mantener una clave, reserva y avance, sin falso solapamiento ni nuevo efecto. Comparar con L-55.
- **L-71.b** Una edición distinta usa otra intención. Cancelar antes del envío, cambiar de viaje o pasar a B nunca reenvía la de A. Resolver un conflicto real con datos actuales sin duplicar.

<a id="l-72"></a>

### L-72 · COM-01 · Conciliar devoluciones en vivo y pendientes

DECIDIR · P1 · esfuerzo M · origen pendiente · antes L-32 · [VERIFICACION.md#L128](VERIFICACION.md#L128)

**Comercio y API.** `A/Controllers/StoreNotificationsController.cs:41-113,144-172` y `A/Services/StoreNotificationProcessingWorker.cs:31-60` divergen al aplicar una anulación. `A/Services/StorePurchaseService.cs:306-328,362-382` concentra los efectos.

**Recomiendo** un único tratamiento idempotente para notificaciones verificadas y reintentos creados por la misma versión. No hay compras previas de usuarios que conciliar. Ensayar L-97 en paralelo para comprobar el acuse y cruzar L-86 antes de habilitar ventas.

- **L-72.a** Con verificador falso reproducir alta, devolución previa y posterior, duplicados y caída tras cada persistencia. Controlador y worker deben dejar el mismo acceso y estado final.
- **L-72.b** Exigir revocación completa o marcador idempotente pendiente que progrese sin nueva entrega externa. Ningún recibo cerrado antes de completar efectos ni concesión reactivada indebidamente.

<a id="l-73"></a>

### L-73 · COM-03 · Recuperar compras únicamente para la cuenta demostrada

DECIDIR · P1 · esfuerzo M · origen pendiente · antes L-34 · [VERIFICACION.md#L130](VERIFICACION.md#L130)

**Comercio y móvil.** `M/Platforms/Android/Services/NativeStorePurchaseService.cs:50-55,131-139` entrega evidencia anidada. `M/ViewModels/PaywallViewModel.cs:279-306,337-377` y `M/Services/StorePurchaseRecoveryService.cs:44-63,93-129` seleccionan candidatos por separado. El backend comprueba titularidad.

**Recomiendo** exigir una correspondencia inequívoca y dejar pendiente lo ambiguo. `M/ViewModels/PaywallViewModel.cs:301-303` y `M/Services/StorePurchaseRecoveryService.cs:44-49` contemplan un candidato único. El servidor comprueba identidad opaca en `A/Services/StorePurchaseService.cs:195-197`. La atribución incorrecta no está demostrada. Compartir la selección entre pantalla y arranque.

- **L-73.a** Simular el formato Android anidado actual y JWS de Apple cuando aplique, con candidato correcto, único contradictorio, incompleto y varios. Ambos recorridos deben elegir la misma evidencia válida o esperar. No admitir un formato dudoso por una supuesta versión previa.
- **L-73.b** Probar cambio A → B y cancelación entre selección y envío. Sin atribución ajena, intento terminal erróneo ni activación local antes de validación remota. Usar dobles de tienda.

<a id="l-74"></a>

### L-74 · DAT-02 · Resolver vínculos de documentos al cambiar idioma

DECIDIR · P2 · esfuerzo M · origen pendiente · antes L-35 · [VERIFICACION.md#L131](VERIFICACION.md#L131)

**Producto y móvil.** `M/Services/ReservationDocumentLinkStore.cs:9-57` y `M/Services/OfflineCacheService.cs:205-220` separan vínculos por idioma pese al índice neutral.

**Recomiendo** hacer la clave de vínculos independiente del idioma antes del lanzamiento y mantenerla aislada por cuenta y viaje. Verificar el prefijo `document-links-` frente a `M/Services/OfflineCacheService.cs:205-220`. Proteger originales según L-69. Si hay copias de prueba que se deben conservar, resolver conflictos explícitamente.

- **L-74.a** Vincular en ES, abrir y quitar en EN, reiniciar y volver a ES. Ninguna reaparición de vínculos eliminados ni mezcla entre viajes.
- **L-74.b** Interrumpir una actualización y repetirla. Conservar el documento y comprobar aislamiento al entrar como B. Probar conciliación de copias divergentes solo si existen entradas que deban conservarse.

<a id="l-75"></a>

### L-75 · H-06 · Definir retención después de la baja

DECIDIR · P1 · esfuerzo M · origen pendiente · antes L-36 · [VERIFICACION.md#L132](VERIFICACION.md#L132)

**Privacidad, integración y comercio.** `A/Services/EmailAccountService.cs:326-422` archiva y revoca. `A/Services/YukuTripSyncService.cs:75-84,121-148` conserva una instantánea y evita republicación. La cascada de `A/Data/TravelCompanionDbContext.cs:755-761` requiere borrado físico. La primera baja ya plantea la decisión. Un mensaje anterior a la baja puede llegar tarde desde el mismo sistema.

**Recomiendo** minimizar a un marcador de versión sin contenido personal salvo necesidad documentada de conservar historial privado con plazo, acceso y purga definidos. Coordinar con L-86. Evitar purgas irreversibles mientras falte una decisión.

- **L-75.a** Dar de baja una cuenta sintética, intentar lectura, entrega tardía y republicación. Mantener el rechazo de instantáneas de viaje previas a la baja y verificar contenido y acceso residuales según política.
- **L-75.b** Repetir con una compra pendiente y una confirmación tardía. Nunca recuperar por error la cuenta, el viaje o los permisos. Demostrar qué queda al vencer el plazo.

<a id="l-76"></a>

### L-76 · EXT-01 · Desacoplar el conflicto de agenda de la traducción

DECIDIR · P2 · esfuerzo S · origen pendiente · antes L-38 · [VERIFICACION.md#L134](VERIFICACION.md#L134)

**API, Shared y MAUI.** `S/Dtos/TravelChatDtos.cs:152-169`, `A/Services/ItineraryService.cs:113-121,141-142` y `M/ViewModels/TravelChatViewModel.cs:1292-1296` vinculan el refresco a una frase. La revisión también puede acompañar otros errores. `M/Services/TravelCompanionApiClient.cs:613` usa la ruta con guion bajo.

**Recomiendo** acordar ahora un código estable de conflicto y modificar ambos extremos juntos. Mantener mensajes localizados para la persona y preservar los alias en uso. Evitar un período de lectura por texto para versiones que nunca se distribuyeron.

- **L-76.a** Con el par actual API y app probar ES/EN, conflicto de viaje, revisión, evento y otros errores, código ausente y desconocido. Refrescar solo cuando corresponda.
- **L-76.b** Conservar las rutas y estados HTTP probados en L-54. Un cambio de traducción debe mantener la decisión del cliente. Una revisión presente con período inválido no debe disparar un falso conflicto.

<a id="l-77"></a>

### L-77 · M-03 · Acordar qué períodos del día se infieren

DECIDIR · P2 · esfuerzo M · origen pendiente · antes L-37 · [VERIFICACION.md#L133](VERIFICACION.md#L133)

**Producto, Shared y edición.** `S/Dtos/TripScheduleDto.cs:55-56`, `S/CalendarExchange.cs:100-104,234`, `M/ViewModels/ItineraryItemEditorViewModel.cs:225-231,544-563` y `A/Services/TripPlanEditorModels.cs:5-22` interpretan límites distintos.

**Recomiendo** reutilizar los cortes de agenda para inferencia únicamente. Si las diferencias de presentación son intencionales, conservarlas y documentar por consumidor. Una clave explícita siempre prevalece. `S/CalendarExchange.cs:100-130,234` deriva el período de la hora al importar. Acordar qué se conserva en una ida y vuelta propia y qué se infiere al recibir calendarios externos.

- **L-77.a** Fijar casos un minuto antes, en y después de cada límite, en ES/EN, con y sin clave explícita.
- **L-77.b** Comparar editor, API, agenda e intercambio de calendario. Una ida y vuelta debe conservar los bloques explícitos y respetar los cortes aprobados sin alterar horas.

<a id="validar"></a>

## Fichas originales · 19 comprobaciones

Registrar datos sintéticos, intervención, resultado esperado y observado, controles positivo y negativo, fuente y artefacto. Para carreras usar barreras con tiempo límite y liberación garantizada. Una ejecución sin alcanzar la barrera queda inconclusa.

Si falla un criterio, conservar la reproducción y mantener el mismo ID. Proponer una corrección local o una decisión explícita si cambian permisos o retención. Si pasa, cerrar solo el ámbito demostrado. Una observación sin medición no justifica una refactorización de rendimiento.

<a id="l-78"></a>

### L-78 · H-01 · Descartar operaciones tardías de la cuenta anterior

VALIDAR · P1 · esfuerzo M · origen sin verificar · antes L-22 · [VERIFICACION.md#L118](VERIFICACION.md#L118)

**Control de sesión para integrar Cuenta.** `M/ViewModels/AccountViewModel.cs:47-62,111-175` y `M/Pages/AccountPage.xaml:128-140` pueden iniciar efectos después de la salida. `M/Services/AuthSessionService.cs:188-219` y las pruebas de salida de L-56 cubren otros órdenes. Falta retener el resultado de Cuenta antes de que comience a escribir.

- **L-78.a** Demorar por separado selección, archivado, GET y verificación de A. Completar salida real y entrada de B con L-56. Liberar A antes del primer efecto local y entre transferencias.
- **L-78.b** Exigir cero navegación, cambios de sesión, transferencia, limpieza o consentimiento tardíos de A en B. Probar también el mismo usuario con otro viaje. Si falla, revalidar el contexto antes de cada efecto y reutilizar `SaveIfCurrentAsync` al guardar. Repetir L-67.

<a id="l-79"></a>

### L-79 · H-05 · Probar publicación de agenda con despacho diferido

VALIDAR · P1 · esfuerzo M · origen parcial · antes L-26 · [VERIFICACION.md#L122](VERIFICACION.md#L122)

**Cobertura parcial de agenda.** `M/Services/MobileBootstrapStore.cs:400-436` comprueba contexto y referencia. `TM/MobileBootstrapConcurrencyTests.cs:215-228` ya retiene el delegado de alta mientras cambia el catálogo y comprueba la publicación correcta. Los casos de cambio de ámbito durante escritura cubren un momento distinto a salir después de encolar el evento.

- **L-79.a** Sobre L-53 y L-55 retener el delegado tras reemplazo, revinculación y alta. Limpiar, cambiar viaje, actualizar de nuevo o salir antes de liberarlo. Repetir el recorrido en la UI de Release antes de publicar la agenda.
- **L-79.b** Una notificación correcta para el estado estable. Ningún acceso a fecha inválida, agenda obsoleta ni recordatorio de un contexto invalidado. Conservar la protección actual si pasa.

<a id="l-80"></a>

### L-80 · MAP-01 · Completar el recorrido de mapa Free en dispositivo

VALIDAR · P1 · esfuerzo S · origen parcial · antes L-13 · [VERIFICACION.md#L78](VERIFICACION.md#L78)

**MAP-01.d pendiente en Release.** `M/ViewModels/FreeMapViewModel.cs:121-140,259-337` y `M/Pages/FreeMapPage.xaml:202-206` cubren la lógica y el enlace. El recurso gráfico era previo.

- **L-80.a** Desde una instalación limpia, pulsar «Crear viaje» sin registro. En cada plataforma que se vaya a publicar probar dos vacíos, botón real de reintento, reapertura, recuperación de ciudad sin cerrar la app, cancelación, cambio de sesión y ciudad válida sin marcadores.
- **L-80.b** Comprobar escala, pines, selección, etiquetas ES/EN, permiso denegado y texto grande. Registrar plataforma y artefacto. Conservar estilos preexistentes y MAP-01.a–c.

<a id="l-81"></a>

### L-81 · UI-01 · Medir retención y actualización real de tarjetas de chat

VALIDAR · P2 · esfuerzo M · origen parcial · antes L-15 · [VERIFICACION.md#L80](VERIFICACION.md#L80)

**UI-01.a, c y d.** `M/ViewModels/TravelChatViewModel.CardLocalization.cs:5-18` y `M/ViewModels/TravelChatViewModel.cs:415-451,1600-1615` reducen suscripciones. Comprobar reemplazos en `M/ViewModels/TravelChatViewModel.Experience.cs:349-356`. Exigir aislamiento y cambio de idioma para publicar el chat. La medición de memoria por sí sola no detiene la integración.

- **L-81.a** Repetir personalización → búsqueda rápida → cierre → cambio de cuenta. Verificar con referencias débiles y raíces qué tarjetas siguen ligadas al VM singleton tras retirarlas de colecciones y vista. Diferenciar retención transitoria y crecimiento entre ciclos.
- **L-81.b** Sobre hilo UI real, cambiar ES/EN. Una notificación por tarjeta activa, selección y período estables, sin datos de A en B. Si persiste retención, podar al sustituir o cerrar y mantener UI-01.b.

<a id="l-82"></a>

### L-82 · NUEVO-06 · Aislar el timeout de limpieza del catálogo

VALIDAR · P2 · esfuerzo S · origen adicional · [VERIFICACION.md#L160](VERIFICACION.md#L160)

**Reproducibilidad.** `TA/FreeBuilderTrialTests.Places.cs:21-29,158-162` agotó 120 s durante la limpieza en ejecuciones solapadas anteriores. [La última ejecución en serie](IMPLEMENTACION_02.md#L237-L253) pasó las 54 pruebas con y sin agrupación de conexiones. `azure-pipelines.yml:155-163` utiliza el filtro PostgreSQL sin agrupación. La causa bajo contención sigue abierta. Reabrir el diagnóstico si el trabajo de CI falla o si se necesita el solapamiento. Una ejecución fallida no se da por buena.

- **L-82.a** En clúster efímero separar tiempo de aserción, cierre de conexiones, bloqueos, checkpoints y DROP. Comparar serie y contención controlada con la misma DLL y las dos configuraciones de pooling. Comprobar que solo se elimina la base creada por la prueba.
- **L-82.b** Exigir resultado funcional y limpieza completa en repeticiones del filtro de CI, sin bases residuales. Si falla, corregir la causa demostrada. Evitar omitir el caso, enmascarar el fallo con reintentos o subir el plazo sin evidencia.

<a id="l-83"></a>

### L-83 · NUEVO-08 · Verificar permisos por viaje en una cuenta mixta

VALIDAR · P1 · esfuerzo M · origen adicional · [VERIFICACION.md#L162](VERIFICACION.md#L162)

**Riesgo de permiso.** `A/Services/UserSessionService.cs:96-135` degrada el modo. L-54 revalida sesión y viaje bajo bloqueo en `A/Services/ItineraryService.cs:42-53`. La prueba gratuita aún se consulta por usuario en `A/Services/ItineraryService.cs:64-73` y `A/Services/TravelAssistantFeedbackService.cs:41-46`. Contrastar con `A/Controllers/MobileController.cs:182-211,383-388,799-800` y `A/Services/TodayRecommendationService.cs:68-82,158-220`. Falta comprobar el resultado efectivo.

- **L-83.a** Crear dos viajes del mismo titular, uno de prueba y uno pagado. Combinar suspensión, expiración, solo lectura y cambio de selección. Usar otro titular como control.
- **L-83.b** Verificar Hoy, detalle, alta y feedback contra el permiso efectivo de cada operación y viaje. Ni el pase ni la restricción del otro viaje deben heredarse. Si se confirma el cruce, bloquear el flujo afectado y resolver junto con L-70.

<a id="l-84"></a>

### L-84 · H-03 · Revalidar vencimientos locales sin conexión

VALIDAR · P1 · esfuerzo M · origen sin verificar · antes L-24 · [VERIFICACION.md#L120](VERIFICACION.md#L120)

**Hipótesis móvil.** `S/ContentAccessPolicy.cs:5-51` y `S/CalendarExchange.cs:24-45` contrastan con listas precargadas en `M/ViewModels/MapViewModel.cs:584,781-787`, `M/ViewModels/TravelChatViewModel.cs:1478-1490` y `M/ViewModels/RecommendationDetailViewModel.cs:149-154`.

- **L-84.a** Cargar una respuesta vigente del contrato actual antes de que expire una concesión. Adelantar el reloj de prueba sin red con vista abierta, reanudar, volver atrás, abrir detalle, exportar y reiniciar.
- **L-84.b** Ocultar lo vencido al reevaluar y antes del siguiente uso, preservando otras concesiones y reservas propias. Si alguna lista lo mantiene, invalidar su proyección en ese punto y repetir L-70.

<a id="l-85"></a>

### L-85 · H-04 · Precisar la discrepancia de contenido de pago sin paquete

VALIDAR · P2 · esfuerzo S · origen pendiente · antes L-25 · [VERIFICACION.md#L121](VERIFICACION.md#L121)

**Diferencia sintética.** `A/Services/RecommendationAccessQuery.cs:14-27` y `S/ContentAccessPolicy.cs:30-51` difieren para Paid sin paquete. `A/Services/PlaceCatalog.cs:45-73`, `A/Models/Recommendation.cs:42-43` y `A/Services/YukuPlaceMapping.cs:17-19` usan valores iniciales y una marca de vista previa distinta. Acreditar si el catálogo de lanzamiento puede generar esa combinación.

- **L-85.a** Ejecutar la matriz con datos sintéticos del catálogo actual, más una fila límite construida para la prueba. Incluir varias concesiones y modos Free, de prueba, de pago y solo lectura. Separar marca de catálogo y política de acceso.
- **L-85.b** Comparar listado, búsqueda, detalle, alta y feedback. Si la fila divergente es inalcanzable, documentar y probar el invariante. Si es válida, acordar política antes de alinear. Evitar ampliar permisos por simetría.

<a id="l-86"></a>

### L-86 · NUEVO-09 · Comprobar confirmación de compra posterior a la baja

VALIDAR · P1 · esfuerzo M · origen adicional · [VERIFICACION.md#L163](VERIFICACION.md#L163)

**Riesgo de reactivación.** `A/Services/EmailAccountService.cs:379-395` cancela intenciones. `A/Services/StorePurchaseService.cs:149-157,388-405,433-434,467-475` comprueba estados iniciales y recarga bajo bloqueo tras verificar. Sigue pendiente probar si la baja intermedia prevalece. `A/Services/TripDraftSnapshotCodec.cs:47-50` puede devolver falso si falta la instantánea.

- **L-86.a** Detener el verificador falso, completar la baja sintética y liberar. Repetir en orden inverso, con viaje archivado, snapshot ausente, recibo duplicado y devolución. Inspeccionar desde otra conexión.
- **L-86.b** Sin concesión, viaje ni sesión reactivada. Debe quedar un resultado conciliable y auditable. Si falla, comprobar estado terminal bajo bloqueo antes del efecto y coordinar L-72 y L-75. Mantener bloqueada la habilitación comercial.

<a id="l-87"></a>

### L-87 · EXT-06 · Distinguir cancelación del modelo y fallo recuperable

VALIDAR · P2 · esfuerzo S · origen pendiente · antes L-46 · [VERIFICACION.md#L142](VERIFICACION.md#L142)

**Servidor.** `A/Services/OpenAiTravelModelClient.cs:38-97` y `A/Services/TravelChatService.cs:737-773` capturan excepciones generales aunque reciben el token.

- **L-87.a** Con transporte falso separar petición cancelada, plazo interno agotado e indisponibilidad ordinaria. Medir llamadas, consultas y eventos posteriores al corte.
- **L-87.b** Una cancelación del solicitante debe detener trabajo innecesario. Un fallo recuperable conserva la respuesta determinista prevista. Si divergen, discriminar cancelación por token antes de la captura general y repetir L-88.

<a id="l-88"></a>

### L-88 · NUEVO-10 · Verificar privacidad de excepciones de IA y SQL

VALIDAR · P1 · esfuerzo S · origen adicional · [VERIFICACION.md#L164](VERIFICACION.md#L164)

**Exposición potencial.** `A/Services/OpenAiTravelModelClient.cs:94-97`, `A/Services/TravelChatService.cs:764-773` y `A/Services/SlowDbCommandLoggingInterceptor.cs:74-82` entregan excepciones completas. `A/Middleware/RequestObservabilityMiddleware.cs:35-50` limita otro emisor. Validar SQL aunque el asistente externo quede apagado. No se ha demostrado una filtración.

- **L-88.a** Inyectar marcas sintéticas en errores, mensajes internos, parámetros y cuerpos mediante dobles. Capturar eventos estructurados, ámbitos, excepciones anidadas y salida formateada de un proveedor local.
- **L-88.b** Cero marcas sensibles. Conservar categoría, código seguro, correlación y diagnóstico útil. Si aparecen marcas, sanear en el emisor afectado y ampliar las pruebas de privacidad. Los destinos externos siguen sin verificarse.

<a id="l-89"></a>

### L-89 · NUEVO-11 · Evitar que un adjunto de A marque una categoría de B

VALIDAR · P1 · esfuerzo S · origen adicional · [VERIFICACION.md#L165](VERIFICACION.md#L165)

**Hipótesis de cambio de ámbito.** `M/Services/TripDocumentAttachmentService.cs:22-40` valida selección y apertura. `M/Services/TripDocumentStore.cs:65-70` guarda el índice y `M/Services/TripPreparationOrganizerStore.cs:52-64` vuelve a resolver el ámbito al marcar. El viaje puede cambiar dentro de una misma sesión. No se ha demostrado que se transfiera el archivo.

- **L-89.a** Pausar entre adjuntar y marcar, y durante la segunda escritura. Cambiar viaje o cuenta, cancelar y simular fallo de la marca y de la compensación.
- **L-89.b** Documento solo en el viaje original. Ninguna marca ni eliminación en B. Comprobar recuperación tras reinicio. Si falla, revalidar el ámbito capturado antes de marcar y compensar.

<a id="l-91"></a>

### L-91 · EXT-04 · Verificar aislamiento del CSV al compartir

VALIDAR · P1 · esfuerzo S · origen sin verificar · antes L-44 · [VERIFICACION.md#L140](VERIFICACION.md#L140)

**Requiere receptor nativo.** `M/Pages/ExpensesPanel.cs:263-269` reutiliza una ruta. `M/Services/SessionLogoutService.cs:61-82` limpia otras salidas. `M/Pages/TripCalendarPage.cs:213-233` ofrece un precedente de nombre único. Probar en la misma instalación con dos exportaciones. Mantener cerrada la exportación si se demuestra mezcla de archivos.

- **L-91.a** En dispositivo y con receptor de prueba local, demorar la lectura autorizada de A, salir, exportar desde B y cancelar en otra pasada. Inspeccionar permisos y archivos temporales al expirar.
- **L-91.b** El receptor de A nunca recibe el CSV de B. Exigir entrega correcta o cancelación segura, sin sobrescritura, permisos excesivos ni residuos tras la caducidad acordada. Si falla, aislar por exportación y delimitar su vida útil.

<a id="l-92"></a>

### L-92 · M-07 · Medir consultas y duplicación de avisos del worker

VALIDAR · P2 · esfuerzo M · origen pendiente · antes L-39 · [VERIFICACION.md#L135](VERIFICACION.md#L135)

`W/Program.cs:17` registra `LoggingNotificationSender`. `W/Services/TravelNotificationScheduler.cs:28-65,106-190` consulta existencia por candidato y relee por aviso. Mantener ámbitos separados de encolado y envío. La prioridad de medición es P2. La entrega única y la revocación se verifican antes de activar envíos externos, incluso con una sola réplica.

- **L-92.a** Medir comandos SQL, filas, p95 y envíos con N y 2N candidatos, una y dos réplicas, dispositivo revocado y fallo tras emitir. Usar emisor de prueba.
- **L-92.b** Verificar elegibilidad, ausencia de envíos duplicados y recuperación. Si domina el coste por candidato, ensayar consulta por lote. Si hay envíos duplicados, priorizar la corrección de integridad aun con latencia aceptable.

<a id="l-93"></a>

### L-93 · M-08 · Medir el coste que precede a un 304

VALIDAR · P2 · esfuerzo M · origen pendiente · antes L-40 · [VERIFICACION.md#L136](VERIFICACION.md#L136)

`A/Controllers/MobileController.cs:83-127` produce el ETag de sincronización consumido por `M/Services/TravelCompanionApiClient.cs:341-358`. `A/Controllers/RecommendationsController.cs:52-83` también puede responder 304. `A/Controllers/PlacesController.cs:12-27` sirve como control de listado 200. Medir por separado la materialización en `A/Services/SupabasePlaceSource.cs:26-87`.

- **L-93.a** En rutas condicionales comparar 200 inicial, 304, actualización y retirada con el mismo origen simulado. Añadir el control 200 de Places. Medir filas materializadas, HTTP, bytes, asignaciones y p95 en servidor y cliente.
- **L-93.b** Solo reutilizar versiones o reducir materialización si se mantienen orden, idioma, visibilidad, invalidación por retirada y aislamiento de titulares. Comprobar que L-53 sigue recuperando datos pendientes.

<a id="l-94"></a>

### L-94 · M-09 · Medir tarifas durante el bloqueo de gastos

VALIDAR · P2 · esfuerzo M · origen pendiente · antes L-41 · [VERIFICACION.md#L137](VERIFICACION.md#L137)

`A/Services/ExpenseService.cs:86-108` obtiene tarifas bajo bloqueo. `A/Services/ExpenseRateService.cs:19-35` y `A/Program.cs:161-165` ya acotan cada llamada y usan caché.

- **L-94.a** Medir duración de la transacción, espera p95 del segundo escritor y llamadas por par de divisas ante acierto, caché fría, demora y error del proveedor falso. Comparar mismo viaje y viajes distintos.
- **L-94.b** Si se adelanta el cálculo, revalidar autorización, revisión y clave al escribir. Conservar importes, redondeo, conflicto, cancelación y repetición tras acuse perdido.

<a id="l-95"></a>

### L-95 · M-10 · Cuantificar el coste de las miniaturas del diario

VALIDAR · P2 · esfuerzo M · origen sin verificar · antes L-42 · [VERIFICACION.md#L138](VERIFICACION.md#L138)

`M/Services/JournalMedia.cs:7-31` y `M/Services/JournalStore.cs:425-431` pueden producir dos copias completas fuera de Android. `M/Platforms/Android/JournalMedia.Android.cs:5-35` ya reduce la miniatura.

- **L-95.a** Con las mismas imágenes sintéticas y orientación conocida, medir bytes cifrados por foto, memoria pico y p95 de guardado y carga en Android y plataformas restantes. Confirmar qué implementación se ejecuta en cada una.
- **L-95.b** Si hay duplicación relevante, adaptar solo esa plataforma. Verificar orientación, privacidad, lectura tras reiniciar y cancelación sin archivos huérfanos. Sin dispositivo, mantener la fila pendiente.

<a id="l-96"></a>

### L-96 · M-11 · Contar lecturas de documentos en la vista de mañana

VALIDAR · P2 · esfuerzo S · origen pendiente · antes L-43 · [VERIFICACION.md#L139](VERIFICACION.md#L139)

`M/Pages/TomorrowOverviewPage.cs:137-152` deduplica tras consultar `M/Services/ReservationDocumentLinkStore.cs:9-18` y `M/Services/TripDocumentStore.cs:152-158`.

- **L-96.a** Instrumentar por carga lecturas de vínculos, descifrados y p95 con reservas que compartan documentos y con IDs distintos. Incluir ausentes, dañados y cambio de viaje.
- **L-96.b** Tras L-69 y L-74, probar si basta leer vínculos una vez y comprobar cada ID único. Conservar estados, orden, aislamiento e invalidación al editar. Evitar una caché global si basta una colección por carga.

<a id="l-97"></a>

### L-97 · COM-02 · Confirmar el acuse del worker comercial desde otro contexto

VALIDAR · P1 · esfuerzo M · origen pendiente · antes L-33 · [VERIFICACION.md#L129](VERIFICACION.md#L129)

**Validar en paralelo con L-72.** `A/Data/DbExecutionStrategy.cs:9-28` limpia el seguimiento. `A/Services/StoreNotificationProcessingWorker.cs:31-60` modifica objetos del lote anterior. Se puede verificar la persistencia del acuse con un proveedor simulado sin esperar una decisión sobre devoluciones. `A/Program.cs:190` registra este worker aunque se bloqueen compras nuevas.

- **L-97.a** Preparar 26 recibos y dos ciclos, incluyendo fallo y duplicado. Leer desde otro contexto intentos, estado y avance del último recibo.
- **L-97.b** Cada éxito sale de la cola y cada fallo cuenta una vez por intento. Si se pierde el acuse, recargar o actualizar explícitamente por ID y repetir con dos consumidores.

<a id="diferido"></a>

## DIFERIDO · 5 trabajos con condición de entrada

Conservar los controles de regresión. Ninguna de estas cinco fichas exige un cambio para lanzar con el alcance actual.

<a id="l-90"></a>

### L-90 · EXT-07 · Condicionar la prueba de la cola de agenda a un productor real

DIFERIDO · P3 · esfuerzo M · origen sin verificar · antes L-47 · [VERIFICACION.md#L143](VERIFICACION.md#L143)

**Retomar si aparece un productor o se habilita el encolado.** En `src` solo se localizó la definición de `EnqueueSaveItineraryItemAsync` en `M/Services/OfflineMutationQueueService.cs:39-92`. El coordinador sí llama a `ReplayPendingAsync` (`M/Services/OfflineSyncCoordinator.cs:54-70`). Los ensayos de L-55 insertan pendientes deliberadamente. Conservar esos controles. Esta conclusión se limita a la cola de agenda y excluye diario, gastos y favoritos.

- **L-90.a** Antes de habilitar un productor, crear pendientes sintéticos del formato vigente y pausar la primera reproducción. Salir, entrar como B y liberar. Repetir con viaje distinto, sesión vencida y reanudación. Contrastar el token inicial con el ámbito consultado en `M/Services/OfflineMutationQueueService.cs:95-179,245-250`.
- **L-90.b** Cero envíos fuera de ámbito. Mantener los pendientes de ambos hasta acuse válido y comprobar L-55 y L-56. Sin instalaciones anteriores no se exige importar colas obsoletas. Si se propone retirar el código, revisar primero llamadas indirectas y pruebas.

<a id="l-98"></a>

### L-98 · M-04 · Conservar las variantes de distancia

DIFERIDO · P3 · esfuerzo S · origen pendiente · antes L-48 · [VERIFICACION.md#L144](VERIFICACION.md#L144)

**Retomar si cambia la regla o se reproduce una divergencia no deseada.** `S/ScheduleReviewAnalyzer.cs:292-302`, `A/Controllers/RecommendationsController.cs:121-136`, `A/Services/DeterministicRecommendationRanker.cs:328-346`, `A/Services/FreeMapPreviewService.cs:142-157` y `M/ViewModels/MapViewModel.cs:791-809` comparten el radio de referencia. La precisión y el uso de los resultados difieren.

- **L-98.a** Caracterizar límites, redondeo, empates y orden en cada consumidor sobre las mismas coordenadas.
- **L-98.b** Compartir únicamente el cálculo equivalente si se preservan todas las decisiones de inclusión y orden. Mantener políticas diferentes explícitas.

<a id="l-99"></a>

### L-99 · M-06 · Preservar la colección de cronología hasta medir su uso

DIFERIDO · P3 · esfuerzo S · origen pendiente · antes L-49 · [VERIFICACION.md#L145](VERIFICACION.md#L145)

**Retomar si la agenda extensa muestra presión de memoria.** `M/ViewModels/ScheduleViewModel.cs:141-147,859,1234,1358-1367` mantiene los recuentos de `SelectedTimelineItems`. `M/Pages/SchedulePage.xaml:291` enlaza `TodaySections`.

- **L-99.a** Medir asignaciones y tiempo por actualización. Revisar enlaces dinámicos, observadores y telemetría.
- **L-99.b** Solo sustituir la colección si se conservan secciones, eventos, selección y recuentos con menor coste. Un binding distinto no demuestra código muerto.

<a id="l-100"></a>

### L-100 · EXT-02 · Mantener separados Discover y bootstrap

DIFERIDO · P3 · esfuerzo S · origen pendiente · antes L-50 · [VERIFICACION.md#L146](VERIFICACION.md#L146)

**Retomar la extracción cuando vuelva a cambiar una regla común.** `M/Services/MobileDiscoverStore.cs:211-250` y `M/Services/MobileBootstrapStore.cs:485-535` tienen claves y comprobaciones de ámbito relacionadas. El segundo cambió durante L-53. Mantener independientes las generaciones y efectos en disco. La comprobación de permisos queda en L-70.

- **L-100.a** Tras L-53 comparar claves por cuenta, viaje, permisos, idioma y catálogo. Probar cancelación y rechazo de contextos antiguos en ambos.
- **L-100.b** Extraer solo funciones puras con paridad demostrada. Mantener publicación y persistencia independientes y repetir la contención de agenda.

<a id="l-101"></a>

### L-101 · EXT-03 · Mantener las proyecciones de paquetes mientras difieran los contextos

DIFERIDO · P3 · esfuerzo S · origen pendiente · antes L-51 · [VERIFICACION.md#L147](VERIFICACION.md#L147)

**Retomar al cambiar el contrato o detectar desalineación.** `A/Controllers/PackagesController.cs:59-78` y `A/Controllers/MobileController.cs:664-683` comparten 19 líneas con materialización y titularidad diferentes.

- **L-101.a** Comparar respuestas JSON para usuario ausente, titular y permiso vencido. Medir consultas, filas y proyección en cada ruta.
- **L-101.b** Compartir únicamente si se preservan permisos, forma del DTO, compatibilidad y coste de consultas. Separar esta decisión del arreglo de paginación de L-59.

<a id="listo"></a>

## Referencia · 10 lotes LISTO ya implementados

Estas fichas conservan el encargo y las referencias de la edición anterior para rastrear las pruebas. Se ejecutaron en orden de L-52 a L-61. La palabra IMPLEMENTADO describe el cambio de código. Consultar [la aceptación y sus límites](IMPLEMENTACION_02.md#L28-L137) para conocer lo probado. Las menciones a versiones anteriores en este apartado describen casos sintéticos del ciclo cerrado. Los criterios vigentes para el próximo ciclo figuran [en la tabla de condiciones](#salida).

<a id="l-52"></a>

### L-52 · NUEVO-04 · Mantener el cambio obligatorio de contraseña tras el código de correo

- IMPLEMENTADO · P1 · esfuerzo M · origen adicional · [VERIFICACION.md#L158](VERIFICACION.md#L158)
- **Regresión de L-05.** `A/Services/EmailAccountService.cs:89-124,182-207` escribe `false` en la cuenta y en el DTO aunque el hash siga intacto. `A/Controllers/AuthController.cs:217-237` permite omitir la contraseña actual cuando la obligación está activa. Cambiar la bandera modifica el flujo de seguridad.
- **Intervención.** En `VerifyCodeAsync` conservar la obligación previa del titular de destino si tiene credencial y devolver el mismo valor persistido. Mantener el comportamiento de cuentas sin contraseña. Conservar hash, reglas de acceso y verificación de contraseña actual. Tras OTP en `M/ViewModels/LoginViewModel.cs:85,131-144`, `M/ViewModels/AccountViewModel.cs:165-175` y `M/ViewModels/PaywallViewModel.cs:189-204` respetar la ruta existente de `M/Services/LocalUnlockRouting.cs:7-11` antes de continuar a Cuenta o compra. La prueba exigida para reemplazar un correo se decide en L-66.
- **L-52.a** En TA extender `TA/CommercePlanningTests.cs:345-370,844-852` con cuentas temporal, permanente y sin hash. Probar vínculo, recuperación y cambio de correo. Releer desde otro contexto, comprobar hash intacto y que el DTO, la base y el siguiente ingreso concuerdan. Solo la credencial temporal mantiene el requisito en esta matriz.
- **L-52.b** En TM y Release probar las tres entradas, cancelación, reinicio y cambio efectivo. No continuar una compra mientras quede pendiente. Tras sustituir la contraseña, rechazar la temporal. Si el ajuste amplía quién puede sustituirla, frenar la entrega hasta L-66.

<a id="l-53"></a>

### L-53 · NUEVO-02 · Componer y guardar actualizaciones de agenda sin perder elementos

- IMPLEMENTADO · P1 · esfuerzo M · origen adicional · [VERIFICACION.md#L156](VERIFICACION.md#L156)
- **Regresión de L-12.** En `M/Services/MobileBootstrapStore.cs:252-301,309-333,342-385` la exclusión empieza después de calcular la agenda. Desde revisión 1, A→2 y B→3 llegaron a dejar solo B en memoria y en las dos copias con revisión 3. El servidor conservaba los datos.
- **Intervención.** Capturar cuenta, sesión, viaje, permisos e idioma al iniciar. Serializar dentro del almacén la revalidación, lectura vigente, composición y guardado de las copias común y por destino. Separar el guardado interno para evitar adquirir dos veces el mismo semáforo. Distinguir invalidación de una descarga vieja y dos ediciones válidas en cola. Aplicar también a borrado, reemplazo y revinculación. En salto, respuesta antigua o lote sin continuidad demostrable, dejar pendiente una recarga canónica. Mantener red y notificación de UI fuera del bloqueo.
- **L-53.a** En TM probar el almacén real con una barrera controlada en la primera persistencia y liberación garantizada. Comparar secuencial, solapado, orden inverso, edición, borrado y lote. Tras converger, A y B una vez cada uno en ambas copias, memoria y vista para las dos altas. Revisiones monotónicas y ningún evento de otro ámbito.
- **L-53.b** Intercalar catálogo, fallo en segunda copia, cancelación, salida y reinicio. Si falta un efecto, 200 seguido de 304 debe permitir recuperar la agenda. Con copias completas no repetir descargas. Incluir una copia antigua ya incompleta con el mismo número y comprobar reparación al forzar lectura canónica. Evitar borrar borradores o prometer detección histórica solo por revisión.

<a id="l-54"></a>

### L-54 · H-02 · Serializar la revisión del itinerario en PostgreSQL

- IMPLEMENTADO · P1 · esfuerzo M · origen pendiente · antes L-23 · [VERIFICACION.md#L119](VERIFICACION.md#L119)
- **Defecto previo confirmado.** `A/Services/ItineraryService.cs:19-24,45-86,181-209` inicia transacción al sustituir, mientras dos altas simples pueden leer la misma revisión. Se observaron dos reservas y dos señales con un único avance. El índice por viaje y clave protege los reintentos de una misma intención.
- **Intervención.** En `SaveItineraryItemAsync` resolver catálogo antes del bloqueo. Usar la estrategia transaccional existente y `A/Data/TripConcurrencyLock.cs:8-24` dentro de la transacción para el viaje resuelto por el servidor. Releer entidades vigentes sin reutilizar una versión seguida obsoleta. Revalidar titular, viaje publicado, fecha, permiso y destino, resolver repetición por clave antes de comparar la revisión y confirmar reserva, señal y revisión juntas. Conservar ambos alias y la respuesta 400 del asistente en `A/Controllers/AiController.cs:167-208`.
- **L-54.a** Extender `TA/PostgresItineraryIdempotencyTests.cs:212-305` con dos contextos, horas y lugares distintos, dos claves y revisión esperada 0. Retener temporalmente la fila, comprobar solapamiento con límite de espera y soltar en limpieza. Exigir un éxito y un conflicto sin efectos parciales. Sin revisión esperada, dos altas compatibles deben dejar dos reservas, dos señales y revisión 2.
- **L-54.b** Repetir con igual clave y acuse perdido, sustitución, otro escritor de agenda y lectura desde un contexto nuevo. Una sola operación por clave. Un viaje independiente debe avanzar durante el bloqueo. Un usuario ajeno y un viaje cambiado deben fallar sin escribir. Probar cancelación antes del commit y omisión del viaje por un cliente anterior.

<a id="l-55"></a>

### L-55 · SYN-01 · Separar acuse del servidor y aplicación local

- IMPLEMENTADO · P1 · esfuerzo M · origen parcial · antes L-12 · [VERIFICACION.md#L77](VERIFICACION.md#L77)
- **Brecha SYN-01.c.** Tras L-53, revisar `M/Services/MobileSyncStateStore.cs:69-87` y `M/Services/OfflineSyncCoordinator.cs:84-162`. Una respuesta exitosa puede ir seguida de un guardado local fallido. Editor, borrado, configuración y cola pueden reconocer la versión igualmente. El chat omite el resultado de la aplicación por lote.
- **Intervención.** Revisar `M/ViewModels/ItineraryItemEditorViewModel.cs:597-609`, `M/ViewModels/ScheduleViewModel.cs:857-858`, `M/ViewModels/BuilderSetupViewModel.cs:419-420`, `M/ViewModels/TravelChatViewModel.cs:1310-1319`, `M/Services/OfflineMutationQueueService.cs:154-171` y el reemplazo en `M/Pages/TripCalendarPage.cs:299`. Reconocer solo la versión aplicada al mismo contexto. Al fallar, conservar la necesidad de lectura tras reinicio, incluso si hay ETag. Nunca reenviar un POST ya confirmado para reparar la caché. Mantener bootstrap para Free.
- **L-55.a** Ampliar `TM/MobileItinerarySyncTests.cs:19-70` con consumidores y coordinador reales. Inyectar resultado falso, error, ausencia de ítem o cambio de viaje antes del acuse. Tras reinicio y 304 recuperar una vez, sin perder edición local ni degradar una versión posterior. Conservar SYN-01.a, b, d y e.
- **L-55.b** Junto con L-54, escribir desde dos clientes, perder una respuesta, repetir la misma clave, reconectar y comparar IDs, contenido y revisión con la base. Probar aplicación parcial de un día y cierre. La clave nueva que crea el editor al reabrir requiere L-71.

<a id="l-56"></a>

### L-56 · CTA-03 · Liberar la salida aunque un recordatorio espere el token

- IMPLEMENTADO · P1 · esfuerzo M · origen parcial · antes L-07 · [VERIFICACION.md#L72](VERIFICACION.md#L72)
- **Brecha CTA-03.c.** `M/Services/ReservationReminderService.cs:77-107` mantiene `_gate` durante la lectura ordinaria. El plazo del HTTP posterior no la interrumpe. `M/Services/SessionLogoutService.cs:61-73` espera `ClearAsync` antes de que `M/Services/AuthSessionService.cs:191-202,394-449` libere la salida. `TM/AuthSessionLogoutTests.cs:125-144` sustituye esa limpieza.
- **Intervención.** Sacar la espera ordinaria de la sección que necesita la limpieza o acotarla con cancelación efectiva. Volver a comprobar generación, cuenta y viaje al retomar y antes de publicar alarmas. Mantener el bloqueo local inmediato, los límites de lectura especial y revocación y el orden del borrado. Evitar limpiezas sueltas que alcancen a B.
- **L-56.a** Ejercitar el coordinador real y recordatorios con adaptadores locales. Retener la lectura al activar A, pedir dos salidas y entrar en B antes de liberar A. La salida debe completar dentro del límite de prueba documentado y sin depender de esa liberación. Cero alarmas o borrados tardíos sobre B.
- **L-56.b** Con token disponible exigir un único intento de revocación y 401 posterior al acuse. Con almacén indisponible o sin red, asegurar salida local tras reiniciar y distinguir revocación remota no confirmada. Repetir con descarga de mapa activa, `M/Services/FreeMapStore.cs:97-130`, y ejecutar L-78.

<a id="l-57"></a>

### L-57 · ADM-01 · Validar el PIN normalizado por el POST de administración

- IMPLEMENTADO · P1 · esfuerzo S · origen parcial · antes L-08 · [VERIFICACION.md#L73](VERIFICACION.md#L73)
- **Brechas ADM-01.b y ADM-01.c.** `A/Pages/Admin/Reservations.cshtml.cs:89-129,641-646,885-886,904-917` recorta en el manejador después de la validación de longitud del modelo. Limitar este lote al alta y a la edición con igual titular. Resolver la transferencia en L-63.
- **Intervención.** Normalizar el campo al enlazarlo antes de validar longitud, reutilizando la regla de recorte. Comprobar seis dígitos en emisión y mantener la edición vacía sin sustituir el hash. Conservar las comprobaciones del servidor, el rol y la protección antifalsificación. No cambiar el acceso histórico.
- **L-57.a** Extender `TA/AdminPinEndpointTests.cs:19-56,70-91` con el formulario real. Aceptar seis dígitos con espacios exteriores. Rechazar texto, espacios interiores, cuatro en emisión y valor reservado. Verificar que entradas inválidas no escriben. Si el reservado cae antes por longitud, comprobar además la política específica directamente.
- **L-57.b** Probar colisión con viaje, borrador pendiente y concesión, cookie sin rol y petición sin token antifalsificación. Releer hash al editar en blanco y repetir acceso histórico con cuatro y seis. ADM-01 sigue abierto hasta comprobar además L-63.

<a id="l-58"></a>

### L-58 · SYN-03 · Hacer visible la preparación sin conexión en Hoy

- IMPLEMENTADO · P1 · esfuerzo S · origen parcial · antes L-10 · [VERIFICACION.md#L75](VERIFICACION.md#L75)
- **Brecha SYN-03.d.** `M/Pages/SchedulePage.xaml.cs:212` solicita el texto de `M/ViewModels/ScheduleViewModel.cs:38-51`. El panel de `M/Pages/SchedulePage.xaml:244` enlaza `M/Pages/TripFolderPanel.xaml:49` con otro contexto, `M/ViewModels/TripPreparationViewModel.cs:105`.
- **Intervención.** Usar el estado ya calculado donde Hoy debe mostrarlo y conservar el resumen de Carpeta. Evitar dos avisos simultáneos de la misma situación o una descarga adicional. Mantener el estilo editorial y los recursos ES/EN.
- **L-58.a** En TM y en ambas superficies comparar manifiesto, estado visible y evento tras fallo de catálogo, vacío legítimo, versión nueva, cancelación, cambio de ciudad y reinicio sin red. Sin estado completo si falta catálogo requerido.
- **L-58.b** Reconectar y recuperar sin reiniciar. Verificar fecha, recurso pendiente, idioma, lectura con texto largo y ausencia de estados de A tras pasar a B. Conservar SYN-03.a–c.

<a id="l-59"></a>

### L-59 · EXT-05 · Evitar desbordamientos de página

- IMPLEMENTADO · P2 · esfuerzo S · origen pendiente · antes L-45 · [VERIFICACION.md#L141](VERIFICACION.md#L141)
- **Defecto confirmado en destinos.** `A/Controllers/Pagination.cs:6-45` multiplica enteros antes de `Skip`. `A/Controllers/DestinationsController.cs:10-34` y `A/Controllers/PackagesController.cs:12-42` comparten la extensión. `A/Controllers/RecommendationsController.cs:73-84` repite la operación en memoria.
- **Intervención.** Calcular el desplazamiento en `long` desde el primer factor. Si alcanza o supera el total, devolver vacío con los metadatos de la consulta. Convertir a entero solo dentro del rango. Reutilizar el cálculo en los tres puntos. Preservar el tratamiento propio de Places.
- **L-59.a** Probar PostgreSQL en destinos y paquetes y el listado de recomendaciones con tamaños 0, 1, 64, 100 y 101. Mantener rechazo de valores inválidos y orden, ETag y permisos en páginas normales.
- **L-59.b** Con una fila, página 67.108.865 de tamaño 64, páginas 21.474.837 y 21.474.838 de tamaño 100 e `int.MaxValue` deben dar vacío con total correcto. Sin repetición de la primera página, SQLSTATE 2201X ni error HTTP 500.

<a id="l-60"></a>

### L-60 · NUEVO-05 · Comprobar toda la visita cuando cruza medianoche

- IMPLEMENTADO · P2 · esfuerzo S · origen adicional · [VERIFICACION.md#L159](VERIFICACION.md#L159)
- **Fallo de función previo.** `A/Services/RecommendationOpeningHours.cs:24-37` compara horas sin distinguir el día final. `A/Services/DeterministicRecommendationRanker.cs:218-233` consume la regla. La presencia de estos horarios en un catálogo real permanece sin comprobar.
- **Intervención.** Comparar visita y franja en un eje común, contemplando la continuación del día anterior en aperturas nocturnas. Exigir contención del intervalo completo y conservar la política actual de datos ausentes, inválidos o de apertura y cierre iguales.
- **L-60.a** En TA fijar ES y EN. La visita 23:30–00:30 queda fuera de 09:00–17:00 y dentro de 22:00–02:00. En la segunda franja admitir 01:00–02:00 y rechazar 01:30–02:30.
- **L-60.b** Extender las pruebas de planificación con varias franjas, huecos, límites exactos y datos desconocidos. Verificar paridad de consumidores y orden de las recomendaciones diurnas.

<a id="l-61"></a>

### L-61 · NUEVO-07 · Corregir el tamaño publicado por el banco de planificación

- IMPLEMENTADO · P2 · esfuerzo S · origen adicional · [VERIFICACION.md#L161](VERIFICACION.md#L161)
- **Metadato erróneo.** `tools/DayPlanPerformance/Program.cs:11-23,38-45` publica 1.000 recomendaciones. En PostgreSQL `TA/DayPlanTestWorld.cs:73-74,99-114` omite el sembrado por ciudad y utiliza la fuente sintética de dos ciudades con 60 elementos cada una.
- **Intervención.** Obtener el tamaño del conjunto efectivamente ofrecido por la fuente antes del tramo cronometrado. Conservar escenarios y formato del resultado. Distinguir cardinalidad de la fuente y candidatos filtrados.
- **L-61.a** En un esquema efímero, contrastar cada campo `recommendations` con la fuente real de la prueba, hoy 120. Mostrar con una variante sintética que el valor se deriva de la entrada.
- **L-61.b** Mantener calentamientos, repeticiones, escenarios y contadores. Si cambia la carga, iniciar otra serie. No atribuir una mejora de velocidad a la corrección del rótulo.

<a id="salida"></a>

## Qué sigue bloqueado y cuándo se levanta

| Decisión | Estado y evidencia exigida |
|---|---|
| Integrar el conjunto en el ámbito interno actual | Incorporar las fuentes y pruebas sin seguimiento indicadas en [INT.1](IMPLEMENTACION_02.md#integracion-02), no solo el diff. Comprobar compilación y regresión en una copia limpia del conjunto. Mantener las exclusiones y la retirada del índice de L-64. |
| Iniciar pruebas internas | Usar base vacía local con datos sintéticos, API de revisión sin ventas ni envíos y app destinada a loopback. La ronda empieza con Free sin registro y PIN de un viaje de prueba. Ver [INT.2](IMPLEMENTACION_02.md#integracion-02). No usar la dirección remota predeterminada de Release ni credenciales de servicios reales. |
| Entregar a nuevos colaboradores o reutilizar la infraestructura | **Bloqueado por L-64.** Confirmar responsables, accesos, vigencia e invalidación cuando corresponda. Decidir el tratamiento de historial, clones y copias. Retirar del índice impide que viajen en el próximo árbol. Los objetos antiguos siguen accesibles en Git. |
| Publicación en tiendas o acceso público | **Pendiente por plataforma.** Probar L-80 y recorridos de Cuenta, navegación tras OTP, reanudación, agenda, caché y denegaciones. Cubrir L-52.b4, L-58.b3, L-67, L-68, L-69, L-70, L-71, L-79, L-81, L-84, L-89 y L-91 según funciones ofrecidas. No dar por validados dispositivo, accesibilidad o servicios externos mediante pruebas de lógica. |
| Datos personales o integraciones reales | Antes de admitirlos resolver la retención de L-75, la custodia del libro de L-65 si se usa y validar L-88 en destinos reales. Verificar los controles operativos de [publicación](docs/production-runbook.md), incluida restauración. |
| Cobros, recuperación o reproceso | Fuera de la ronda. Requieren L-72, L-73, L-86 y L-97 con pruebas de titularidad y baja. El interruptor de compras nuevas por sí solo no controla recibos ni trabajadores. |
| Envío externo de avisos | Fuera de la ronda. Verificar L-92, consentimiento, destinatario y deduplicación antes de usar un proveedor. |

En pruebas, detener el flujo afectado si aparece acceso cruzado, pérdida de datos, recuperación de un permiso revocado o duplicación de escrituras. No se ha autorizado un despliegue, una publicación, el envío de datos a terceros ni cambios de credenciales o del historial.

<a id="protocolo"></a>

## Protocolo para la implementación posterior

1. **Fijar la entrada.** Registrar la huella de esta revisión, HEAD, estado, índice, diff y archivos sin seguimiento. Antes del primer cambio dejar una lista de aceptación bajo control de versiones para el alcance aprobado. Mantener el ID original, sufijos heredados y criterios L-xx.a/b. Desglosar los resultados independientes con subíndices, responsable, recorrido, prueba y estado. Mantener el registro del ciclo anterior intacto.
2. **Una entrega pequeña por lote.** Empezar por el caso que falla y un control que deba seguir pasando. Reutilizar servicios y límites de proyecto existentes. Si se divide el cambio, verificar todas las dependencias incluidas. Ante una regresión, aislar el cambio y conservar pruebas, borradores y datos de conciliación. Nunca restaurar permisos revocados ni reintroducir credenciales antiguas.
3. **Probar el flujo real.** Reutilizar las regresiones [ya ejecutadas](IMPLEMENTACION_02.md#L143-L202) y los dos proyectos auxiliares de móvil. Probar desde el consumidor efectivo, incluidos los cortes después del commit. Usar código de producción y sustituir solo fronteras como transporte, reloj y dispositivo. Registrar que se alcanzó la contención además de las aserciones finales.
4. **Preparar el conjunto exacto.** Revisar por fragmento los archivos con trabajo previo, los recursos de FreeMap y las fuentes enlazadas. Usar la [lista de dependencias del candidato anterior](IMPLEMENTACION_02.md#L206-L235). No incorporar documentación de diseño o cambios ajenos. Reconstruir en una copia limpia con las entradas exactas que se vayan a integrar.
5. **Verificar con aislamiento.** Ejecutar la prueba focalizada y después las suites afectadas. Repetir API, Shared, MAUI, worker, analizadores y pruebas completas según los [comandos locales](IMPLEMENTACION_02.md#L255-L300). Usar salidas distintas por plataforma, TA bajo artifacts de la raíz, datos sintéticos, PostgreSQL efímero local y dobles de proveedores. Evitar producción, correo, tiendas y secretos reales.

| Área | Comprobación mínima sobre el nuevo árbol |
|---|---|
| .NET 10 | `dotnet build <proyecto> -c Release --verbosity minimal -p:RunAnalyzers=true -p:EnableNETAnalyzers=true --artifacts-path <salida>`. Incluir el banco si cambia la planificación. Usar la restauración local aislada documentada en el enlace anterior. |
| xUnit | `dotnet test <proyecto-de-pruebas> -c Release --verbosity minimal --artifacts-path <salida>` con resultado TRX por ejecución para TA, TM y TS. Revisar omitidos, aserciones y multiplicidad de casos. No regenerar snapshots para obtener verde. |
| PostgreSQL | Ejecutar TA con `TRAVELCOMPANION_TEST_POSTGRES` exclusivo de pruebas. Enumerar y ejecutar `--filter "FullyQualifiedName~Postgres"` con y sin pooling, como control de `azure-pipelines.yml:155-163`. Confirmar que los casos nuevos que requieren PostgreSQL entran en el filtro. Separar carga en paralelo de la referencia en serie. |
| MAUI | Compilar Release en Android y Windows para la comprobación local. Para publicar en iOS o Mac Catalyst verificar el puente nativo y el binario correspondiente en un Mac preparado. Revisar trimming, AOT y advertencias por destino. Conservar la configuración de bindings de localización. |
| Contratos actuales | Ejercitar app y API actuales, datos ausentes e inválidos, sesión ausente, Free, prueba, pago, suspensión, solo lectura, titular, ajeno y archivado según alcance. Contrastar 401, 403, conflicto según ruta, 410, 429 y 503, cancelación y reintento. Los DTO simulados y las pruebas directas de servicio se acreditan por separado de las pruebas HTTP y nativas. |

**Prueba nativa.** Usar API local de revisión. Entrar a la demo sin registro y usar PIN o contraseña donde corresponda. Mantener los ajustes del sistema, sin biometría ni TalkBack. Dejar explícita la falta de cobertura de lector de pantalla. Probar inicio frío y caliente, suspensión, reanudación, navegación atrás, doble toque, permiso denegado, carga, vacío, error, reintento y trabajo sin conexión. Cubrir ES/EN, teclado, textos largos, escala ampliada solo en la app, contraste, descripciones accesibles y controles de al menos 48 dp. Documentar resultado y versión del dispositivo sin datos personales. Si cambia un binario o su entrada, repetir la evidencia afectada.

<a id="mediciones"></a>

### Mediciones para L-92 a L-96

Usar Release, el mismo conjunto sintético y configuración por comparación, calentamiento separado y repeticiones suficientes para informar tamaño de muestra, mediana, p95 y dispersión. Distinguir frío y caliente. Guardar comandos, dispositivo o servidor, contadores y resultados funcionales por escenario. Acordar presupuesto de latencia, memoria o consultas antes del ensayo. Promover una optimización solo si hay un coste reproducible que justifique el cambio y el candidato mejora la métrica fuera de la variación observada sin alterar resultados.

## Referencia histórica · revisión previa a la segunda entrega

- Repositorio local en `main`, HEAD `ae7f96e71d93812bd15879f568bc8aa825e14914` más el árbol de trabajo. Estado de producto confirmado en [AGENTS.md](AGENTS.md#L5-L9). La revisión solo actualiza este plan. No modifica la aplicación, la configuración, los hallazgos de origen ni el registro de implementación.
- [VERIFICACION.md](VERIFICACION.md) conserva la evidencia original con SHA-256 `9910E21920E12D792AE63A2F2BC7C4809B182BDC4ADE980B8011E78AD67ABB74`. [IMPLEMENTACION_02.md](IMPLEMENTACION_02.md), SHA-256 `3758D1224AE0B48CABEE6C9DA8C2007A99F77E44801C929590F028C2412C660C`, hace referencia a la edición anterior del plan, SHA-256 `437396829C73438B1F44C123445035CCC05CBAEC25254337ACFCA3B54AD6FF81`. Sus condiciones de integración reflejan los supuestos de entonces. Para decidir prioridades después de L-67 y L-78 rige la tabla superior.
- [Evidencia histórica del último candidato](IMPLEMENTACION_02.md#L237-L253). Hubo 705 pruebas aprobadas en API, 846 en Mobile y 109 en Shared. En total, 1.660 aprobadas, ninguna fallida y una omitida por falta de una exportación privada. Las 54 de PostgreSQL estaban incluidas en API. Android y Windows compilaron con advertencias. Faltaron referencias locales de Apple y Xcode. Quedaron pendientes [L-52.b4 y L-58.b3](IMPLEMENTACION_02.md#L302-L308), navegación tras OTP y verificación visual sin conexión. Siguen siendo controles de Release de las pantallas incluidas.
- Revisión documental y estática de las 40 fichas, sus llamadas, configuración base y pruebas existentes. No se repitieron builds, suites ni recorridos de dispositivo para esta edición. Tampoco se verificaron entornos desplegados, contenido de planes de infraestructura, credenciales, configuraciones externas ni tiendas. No se da por hecho que se lanzarán todas las plataformas o se habilitarán ventas el primer día.
