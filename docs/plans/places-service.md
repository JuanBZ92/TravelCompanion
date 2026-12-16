# Servicio de lugares y datos de viaje

Objetivo acordado el 16 de diciembre de 2026. El catálogo lo administra Manu en Supabase. TravelCompanion compone los datos de viaje desde Render y solicita los lugares a un servicio de lectura. Render guarda los favoritos por usuario. El teléfono conserva su caché y los cambios pendientes. No se requiere compatibilidad con el catálogo local anterior.

| ID | Flujo | Comprobación | Estado |
| --- | --- | --- | --- |
| PL-01 | Servicio de lugares | Conexión independiente y de solo lectura, campos públicos, claves estables por place_id y soporte ES/EN | Validado en local |
| PL-02 | Mapa y búsqueda | Probar las cuatro combinaciones de en_app y free, posiciones reales, ficha, permisos y filtro de Google | Validado en local |
| PL-03 | Consulta actualizada | Cambiar un lugar entre solicitudes y comprobar versión móvil, caché y baja sin webhook, tarea diaria o réplica | Validado en local |
| PL-04 | Viajes | Guardar sin fila local, conservar actividad, reservas y referencias al retirar un lugar, impedir cambios de viajeros Premium | Validado en local |
| PL-05 | Otros consumidores | Revisar Hoy, planificación, asistentes, administración, rutas, favoritos y permisos | Validado en local |
| PL-06 | Fallos y aislamiento | Simular pérdida de Supabase, mantener los datos del viaje y no borrar la caché ni exponer secretos | Validado en local |
| PL-07 | Entrega local | Migración probada localmente, pruebas API, compartidas y móviles, compilación Android, documentación y límites de validación nativa | Validado en local |

Esta fase no autoriza cambios en la infraestructura, la apertura o cierre de revisiones, el despliegue ni escrituras en el proyecto de Manu.

## Evidencia del 16 de diciembre de 2026

| ID | Implementación y verificación |
| --- | --- |
| PL-01 | `SupabasePlaceSource` y `PlaceSelection`. Dos lecturas reales consecutivas con el rol de lectura de Manu produjeron la misma versión. Se obtuvieron 354 identificadores únicos publicados en 11 ciudades normalizadas, 2.597 excluidos, cero fichas gratuitas y cero hoteles clasificados. Los hoteles y los dos idiomas se verificaron con datos sintéticos. |
| PL-02 | `FreeBuilderTrialTests.Places`, `FreeMapEndpointTests` y `DistancePolicyCharacterizationTests` cubren la API, filtrado de Google, fichas, posiciones y reglas de Free y Builder. `FreeMapStoreTests` y las pruebas del modelo de vista comprueban la caché y la selección. |
| PL-03 | La prueba de dos bases modificó nombre, free y en_app entre solicitudes. Cambió la versión sin cambiar el GUID. `MobileSyncCacheEntry` detectó cambios aunque el número bajara. |
| PL-04 | `PostgresItineraryIdempotencyTests` comprueba la ausencia de las tablas de catálogo y el guardado concurrente. La prueba de dos bases conserva el plan después de una baja. `YukuTripEndpointTests` comprueba la publicación Premium y el rechazo de ediciones del viajero, incluido el viaje de noviembre. |
| PL-05 | Revisión de consultas en Hoy, planificación, rutas y administración. `PostgresDayPlanTests`, `TravelChatServiceTests`, `ItineraryBuilderServiceTests` y `FreeBuilderTrialTests` cubren generación, edición, referencias y permisos. Los favoritos tienen pruebas de idempotencia, cambio de cuenta, reintento y revocación. Administración y rutas se verificaron por código y compilación, sin recorrido manual. |
| PL-06 | Al desconectar la tabla de prueba se comprobó el 503 de mapa y la disponibilidad de Hoy, carga inicial, estado, agenda y borrado del favorito. `BuilderSetupViewModelTests` comprueba conservación de la versión en caché, expiración y recuperación. |
| PL-07 | PostgreSQL 17 temporal en loopback con esquemas aislados. Migraciones aplicadas y probadas localmente, sin modificar Render ni Supabase. Se retiró el clúster de pruebas al terminar. Guía en [yuku-catalog.md](../yuku-catalog.md). |

## Ejecución y artefactos

- Base Git `389dac0a96b4cc707e8aa15941d4657681f80e52`. SHA-256 de los 95 archivos modificados, eliminados y nuevos de `src`, `tests` y `tools/TravelCompanion.CatalogAdmin` por ruta ordenada, espacio y SHA-256 en mayúsculas o DELETED, unidos con LF y codificados en UTF-8 sin LF final, `B5EC63F25B35A6EA9C41A0F660338A3AF65F491989DDC6F1641B8DA242CDAE7A`.
- API, 608 aprobadas. Lógica móvil, 737 aprobadas. Shared, 109 aprobadas. Cero omitidas o fallidas. Compilaron la API, el worker de notificaciones, CatalogAdmin y Android Debug. NuGet informó advertencias existentes NU1902 y NU1903 sobre System.Security.Cryptography.Pkcs y System.Security.Cryptography.Xml. El APK compiló sin advertencias.
- SHA-256 de `TravelCompanion.Api.dll` verificado en la salida de pruebas y en la compilación, `9089C7B5BC7F48C4530FA3AE0FAA07748D2FD156C33F4EB68BF62143EE23D95D`.
- SHA-256 de `TravelCompanion.Notifications.Worker.dll`, `28E3E65422A2F4A178883EA762A0C2616E66CED5BF76221867236335E02368AB`. SHA-256 de `TravelCompanion.CatalogAdmin.dll`, `4E16C8367000A207403DF2762972D6AE0A7DE77907D01010F0428E482669E25E`.
- SHA-256 de `com.yuku.travelcompanion.app-Signed.apk`, `F0A8A72E78B34AFB316394F454624938E442B657FCA621B19CBBDC4D437CF4DB`.
- Queda pendiente la validación visual y nativa de la ficha, los estados de carga y reintento, el mapa y la recuperación sin conexión. ADB no enumeró teléfonos y no se detectó un emulador disponible. No se ejecutó TalkBack. No se validó latencia desde producción ni se publicaron cambios.
