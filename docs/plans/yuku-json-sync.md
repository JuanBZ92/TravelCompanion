# Yuku · Importación y sincronización Premium

Fase 1. La publicación se confirma en el administrador de TravelCompanion con una exportación de Yuku. La conexión con Vercel y la entrega por SignalR corresponden a la fase 2.

| ID | Flujo de producción | Verificación focalizada | Estado |
| --- | --- | --- | --- |
| YJ-01 | Administración, carga y vista previa | Autenticación, antifalsificación, tamaño, formato, datos sensibles, token de un uso y ausencia de escrituras del viaje | Verificado en HTTP y en el lector |
| YJ-02 | Lectura del viaje de noviembre | 10 días, 40 franjas, 89 selecciones, 17 reservas, 4 con varios turnos, 3 estadías y día de salida | Verificado con el archivo local en memoria |
| YJ-03 | Alta Premium y consulta móvil | Inicio por PIN independiente, agenda, Hoy, versión de sincronización y rechazo de edición | Verificado en HTTP |
| YJ-04 | Reimportación | Identidad, cambio de hora, movimientos, cancelación, altas, bajas y lugares repetidos | Verificado |
| YJ-05 | Versiones e historial | Repetición, orden, conflicto, vista previa obsoleta y reintento tras error | Verificado |
| YJ-06 | Aislamiento | Viajes ajenos, Builder, archivo, cambio de titular, agenda manual, diario, gastos, favoritos, documentos y notas de operador | Verificado |
| YJ-07 | PostgreSQL y entrega diferida | Migración, atomicidad, concurrencia, fechas desplazadas, una tarea por revisión efectiva y receptor de prueba | Verificado en PostgreSQL 17 y con el worker en memoria |
| YJ-08 | Compatibilidad móvil | Compilación Android y cobertura nativa registrada por separado | Compilación correcta. Sin dispositivo conectado para comprobación nativa |

## Uso en administración

1. Aplicar la migración `20261215112119_AddYukuTripPublications` al desplegar la API. El destino Japón debe tener el identificador `japon`. En el piloto la zona horaria es `Asia/Tokyo`.
2. Descargar el JSON completo en Yuku. En TravelCompanion abrir **Viajes → Importar viaje de Yuku** en `/admin/import/yuku-trip`. Elegir si se autoriza compartir códigos con todo el grupo. Pueden contener nombres. Por defecto se excluyen y una actualización sin esa opción también los retira de la agenda vigente.
3. Revisar la fecha de versión, las altas y bajas, los cambios de horario y el detalle diario. Solo se usa el alojamiento principal. Si las personas necesitan ver hoteles diferentes, separar los viajes antes de publicar. Las reservas con varios turnos conservan los horarios juntos en las notas, sin recordatorio individual. El hotel de un día de salida queda como referencia.
4. Confirmar en menos de 10 minutos. En la primera publicación definir un PIN nuevo de seis cifras. Cada identificador de Yuku crea su propio viaje Premium y su propia cuenta de grupo. Para actualizar, mantener el mismo `slug` y exportar con un `updatedAt` posterior. Un cambio de `slug` se interpreta como otro viaje. No se vinculan viajes existentes por título ni por PIN.
5. Si la vista previa vence, el servidor se reinicia o cambia el viaje, volver a revisar el archivo. Si hay un borrador local, resolverlo antes de importar. Una publicación fallida se puede reintentar. Para corregir una publicación válida, exportar la versión corregida desde Yuku con fecha nueva.

## Contrato y límites

El lector admite el formato de noviembre con cuatro franjas por día. Rechaza secciones incompletas, actividades `fixed` sin formato conocido y movimientos ambiguos. Vincula las fichas del catálogo solo por coincidencia inequívoca de Google Place ID en Japón. Conserva los enlaces de Maps válidos en las reservas del servidor. La exportación original y el PIN del operador quedan fuera del historial. Cada versión guarda únicamente el plan normalizado, incluidos los códigos si se autorizaron en esa versión. Tratar el historial como información privada.

La identidad de visita utiliza `occurrenceId` cuando existe. En su ausencia combina lugar, día, franja y sección, y conserva el ID local si hay un único movimiento posible. Antes de activar la publicación automática acordar con Manu identificadores inmutables de viaje y visita, una versión ordenada y un envío autenticado desde el servidor de Yuku.

En fase 1 el cliente obtiene los cambios al sincronizar con conexión. La misma transacción persiste la revisión y el trabajo `YukuPublished`. En fase 2 registrar un `ITripPublicationListener` que verifique el acceso vigente al viaje y avise por SignalR solo a sus sesiones autorizadas. El receptor debe tolerar reintentos y descartar revisiones anteriores. No se instalaron dependencias de SignalR.

## Evidencia local del 15 de diciembre de 2026

Las clases `YukuTripSyncTests` y `YukuTripEndpointTests` cubren el piloto. Para repetir las nueve pruebas, configurar `TRAVELCOMPANION_TEST_POSTGRES` para un PostgreSQL local de pruebas y `YUKU_NOVEMBER_JSON` con la ruta privada a la exportación original. Esta última prueba usa una base en memoria, cambia una cena de 20:00 a 21:00 y comprueba la misma sesión en agenda y Hoy. PostgreSQL usa datos sintéticos en un esquema temporal.

- `dotnet test tests/TravelCompanion.Api.Tests/TravelCompanion.Api.Tests.csproj --verbosity minimal` pasó las 598 pruebas, sin omisiones.
- `dotnet build src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj -f net10.0-android --verbosity minimal` terminó sin errores ni advertencias. Sin cambios de cliente. No se ejecutaron pruebas nativas, sin conexión ni de lector de pantalla.
- Base de trabajo `18ca90c7a724630e5c2e6c8383e08ad479389e77`. SHA-256 de las 14 rutas de código y pruebas modificadas, ordenadas con su hash en mayúsculas y separadas por LF, `74092ECEE477D3835ED9E13A862FFCEA950BC662784EF0764CCF02A5B290F757`.
- SHA-256 de TravelCompanion.Api.dll `8B716AB25E20B951C6D5339F1BD9495EAF563605687D01951A281D4791CEA36C`, TravelCompanion.Api.Tests.dll `A223261D0B981592F46CC0F4C01216920C43673D73E3AA956C9E8E102D5DAECB` y APK firmado de depuración `0F734066F32C823CF5C4746B7FFAC036E54CC1D751CA7CC3965F83B1983BAE87`.
