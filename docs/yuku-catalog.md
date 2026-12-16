# Lugares de Yuku y datos de viaje

Manu administra los lugares en Yuku. El móvil consulta la API de TravelCompanion y nunca recibe credenciales de PostgreSQL.

| Responsable | Datos | Acceso |
| --- | --- | --- |
| Servicio de lugares | Supabase, tabla `public.yj_lugares` | Lectura con el rol dedicado del proyecto de Manu |
| Servicio de viajes | PostgreSQL en Render | Cuentas, permisos, configuración de ciudades, itinerarios, reservas, gastos, favoritos y referencias a lugares |
| Aplicación | Almacenamiento del dispositivo | Última descarga autorizada y cambios pendientes de favoritos por cuenta |

## Cómo publicar un lugar

1. Crear la ficha en Yuku con un `place_id` único, nombre, ciudad, tipo y coordenadas válidas. Para hotel se reconocen hotel, ryokan, hostel y alojamiento.
2. Marcar `en_app`. Marcar también `free` para habilitar la ficha en el mapa gratuito.
3. Guardar y abrir el mapa o volver a buscar desde TravelCompanion con conexión. Las solicitudes nuevas leen el cambio confirmado. Una vista ya abierta puede mantener su copia hasta la próxima actualización.

| en_app | free | Mapa Free | Búsqueda Free | Acceso completo |
| --- | --- | --- | --- | --- |
| No | Cualquier valor | Oculto | Oculto | Oculto |
| Sí | No | Pin bloqueado | Oculto | Ficha y búsqueda |
| Sí | Sí | Pin con ficha | Visible | Ficha y búsqueda |

El mapa Free sigue usando la selección de ciudades habilitadas en Administración. Si se agrega una ciudad, habilitarla en Mapa gratuito. Todos los pines usan las coordenadas del lugar con seis decimales. Un pin bloqueado lleva una clave opaca y la posición real. Es posible deducir el establecimiento por su ubicación aunque la respuesta omita el nombre y la ficha. La distancia ordena los resultados y no habilita el acceso.

## Límite del servicio

`IPlaceSource` entrega la selección editorial y las claves excluidas que permiten filtrar coincidencias externas de Google. `SupabasePlaceSource` utiliza una conexión separada, SSL y una transacción de solo lectura. El proceso de la API aloja ambos servicios. El lector desconoce las cuentas y los viajes de Render. Puede sustituirse por un cliente HTTP si se extrae el servicio en otro despliegue.

En esta etapa cada solicitud que necesita el catálogo lee la selección completa una vez. Los lugares ocultos solo aportan sus identificadores. No hay réplica persistente, importación de Excel de lugares, webhook, tarea diaria ni SignalR. El alta de un lugar no modifica una reserva. La publicación de un itinerario Premium desde Yuku conserva su flujo y su firma propios. El viajero Premium sigue en modo de consulta.

El identificador de una ficha se deriva de `place_id` y distingue mayúsculas de minúsculas. Cambiar el nombre, las notas o el acceso conserva el vínculo. Cambiar la clave crea otra identidad. Al guardar una actividad se conservan los datos de viaje necesarios para mostrarla y navegar aunque se retire la ficha. Los favoritos guardan solo la referencia y el usuario.

`sync-state` combina los cambios locales con una huella determinista del contenido publicado. Comparar por desigualdad. El valor puede disminuir. El móvil conserva su intervalo de comprobación en segundo plano de 15 minutos. Una búsqueda enviada al servidor no espera ese plazo. No hay actualización automática de una pantalla abierta en tiempo real.

Si la lectura falla, los endpoints exclusivos del catálogo devuelven 503 con `catalog_unavailable`. El estado de la sesión y la carga inicial indican `catalogAvailable=false`. Los datos personales y la agenda siguen disponibles. El móvil conserva el último catálogo local del mismo usuario, viaje, idioma y modo de acceso. Una sesión vencida o una ficha cuya baja ya se confirmó no recupera permisos por estar en caché.

## Preparación del despliegue

1. Rotar la credencial que se compartió durante el piloto. Configurar solo en el backend `ConnectionStrings__YukuPlaces` como secreto de entorno, en formato Npgsql. Ejemplo sin datos reales.

   ```text
   Host=<pooler>;Port=5432;Database=postgres;Username=<rol.proyecto>;Password=<secreto>;SSL Mode=Require
   ```

   Usar el pool de sesiones con acceso exclusivo de lectura a la tabla. El lector limita el pool a diez conexiones por proceso. Mantener `ConnectionStrings__TravelCompanionDb` o `DATABASE_URL` para Render y `FreePreview__MarkerObfuscationKey` para los pines. La vieja clave del webhook del catálogo se retira de la configuración. No cambiar la clave de firma de los viajes.

2. Verificar que la base de viajes incluye el destino `japon`. Antes de migrar, comprobar que el catálogo local sea prescindible y hacer un respaldo. La migración `20261216124224_SeparatePlaceReferences` elimina las cinco relaciones con el catálogo, sus cuatro tablas y agrega los campos de notas de las actividades. `20261216125922_AddTravelerFavorites` crea la tabla de favoritos. El retroceso del esquema no restaura el contenido eliminado. Recuperarlo requiere el respaldo.
3. En una ventana coordinada, detener las versiones que usan la tabla anterior, aplicar las migraciones según [el procedimiento de producción](production-runbook.md) y publicar la API y el cliente de esta versión. La migración se ejecuta por separado del inicio normal. No habilitar el PR de webhook de Yuku.
4. Verificar `/health/ready` para la base de viajes y `/api/mobile/sync-state` con sesión válida para el catálogo. Probar una ficha visible y otra bloqueada en una ciudad habilitada, cambiar su descripción y volver a consultar. Comprobar que retirar una ficha no elimina la reserva guardada. Validar conectividad y tiempos desde Render antes de habilitar tráfico.

## Validación local

La prueba `FreeBuilderTrialTests.Separate_places_database_changes_are_visible_without_sync_and_saved_travel_survives_withdrawal` requiere PostgreSQL local mediante `TRAVELCOMPANION_TEST_POSTGRES` y permiso para crear una base temporal. Usa dos bases aisladas y datos sintéticos. Ninguna prueba automatizada escribe en Supabase ni necesita su contraseña.
