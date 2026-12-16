# Catálogo de Yuku en TravelCompanion

Manu trabaja en el Curador de Yuku. Al guardar una ficha publicable, un [webhook de Supabase](https://supabase.com/docs/guides/database/webhooks) envía el cambio firmado a TravelCompanion. Una tarea diaria en el mismo proyecto comprueba el catálogo y recupera avisos perdidos. La API los guarda en PostgreSQL para las búsquedas, el mapa, el asistente y la descarga móvil. El móvil sigue consultando la API de TravelCompanion.

La publicación de [viajes Premium](yuku-publication-api.md) conserva su propio endpoint y su clave. El catálogo se ofrece a cada viajero según sus permisos. Cambiar una ficha no cambia horarios, reservas, notas ni permisos de edición de un viaje.

## Qué hace Manu

1. Crea o edita una ficha en el Curador. Para hoteles usa el tipo `hotel`, `ryokan`, `hostel` o `alojamiento`. Completa nombre, ciudad, identificador de Google y coordenadas.
2. Activá `en_app` para publicar la ficha. Activá también `free` si la ficha se puede consultar sin pase. El estado editorial no decide la publicación.
3. Para retirarla, desactivá `en_app` y conservá el identificador de Google. La baja envía solo ese identificador, incluso si `free` sigue activo. Al volver a publicarla se recupera el mismo identificador interno.

| en_app | free | Mapa Free | Búsqueda Free | Catálogo con pase |
| --- | --- | --- | --- | --- |
| No | Cualquier valor | Oculto | Oculto | Oculto |
| Sí | No | Pin bloqueado | Oculto | Ficha disponible |
| Sí | Sí | Pin y ficha | Disponible | Ficha disponible |

La tabla se aplica a lugares válidos del catálogo de Yuku y respeta los permisos de paquetes y administración. La vista gratuita del mapa mantiene las ciudades habilitadas. El pin bloqueado informa la latitud y longitud guardadas, con seis decimales y una clave opaca. No incluye nombre, categoría, identificador público ni ficha. La posición exacta puede permitir identificar el lugar en otro mapa. Al tocarlo, la app ofrece el pase. La búsqueda externa filtra los mismos identificadores de Google retirados o bloqueados para esa sesión.

El webhook se encola al editar. El respaldo diario se programa a las 03:17 de la zona de Cron, que debe verificarse al activar. La aplicación muestra el cambio al sincronizar con conexión. La comprobación de fondo del móvil puede reutilizar la versión durante 15 minutos y depende de la actividad de la app. Sin conexión queda la última descarga válida. Una descarga interrumpida tras un cambio de versión deja pendiente la actualización para el siguiente intento. No se ofrece entrega inmediata ni se usa SignalR.

## Activación por entorno

1. Desplegar la API en pruebas y aplicar las migraciones, incluidas `20261215124327_AddYukuCatalogSync`, `20261215155414_TrackYukuPlaceVersions` y `20261216113758_AddFreePreviewSelection`. Comprobar que existe el destino `japon`. Comprobar `FreePreview__MarkerObfuscationKey` para generar las claves opacas de los pines en producción. Mantener desactivado cualquier publicador anterior.
2. Generar para ese entorno 32 bytes aleatorios codificados en Base64 estándar. Guardar la clave como `YukuPublishing__CatalogSigningKey` de la API y en el secreto `yuku_tc_catalog_key` del [Vault de Supabase](https://supabase.com/docs/guides/database/vault) de Yuku. Mantenerla separada de la firma de viajes. El secreto `yuku_tc_api_origin` debe contener solo el origen HTTPS sin barra final. La API no necesita credenciales de Supabase. Con la clave vacía el endpoint queda inactivo.
3. En Yuku seguir `docs/travelcompanion-catalog.md`. El administrador ejecuta `prepare.sql`, revisa `preview.sql` y valida la primera llamada a `yuku_tc.reconcile()` en pruebas. Verificar las respuestas de cada lote antes de ejecutar `activate.sql`. Verificar los totales por `en_app` y `free` en `yuku-japan-web`. No usar el paquete anterior que filtraba por estado. Las fichas incompletas se omiten.
4. Después de activar, repetir el repaso manual y probar una edición, una baja y una reactivación en la búsqueda y el mapa. Comprobar identidad y permisos, la siguiente ejecución de [Cron](https://supabase.com/docs/guides/cron/quickstart) y la recuperación al volver a tener conexión. Repetir en producción solo con autorización y claves propias.

La tarea de GitHub Actions de cada 15 minutos se retiró. Ambos envíos usan las mismas reglas en `scripts/travelcompanion/prepare.sql` del repositorio de Yuku. El publicador Python previo se conserva como herramienta de diagnóstico y carga local inicial. No debe programarse en paralelo con Supabase.

## Contrato de la API

`POST /api/integrations/yuku/v1/catalog/sync` recibe JSON UTF-8. El siguiente ejemplo usa coordenadas y lugares ficticios.

```json
{
  "sourceUpdatedAtUtc": "2026-12-15T12:05:00.000000Z",
  "perPlace": true,
  "items": [
    {
      "googlePlaceId": "ChIJdemoHotel",
      "name": "Sakura Inn",
      "city": "Tokyo",
      "kind": "hotel",
      "free": false,
      "lat": 35.681,
      "lng": 139.767,
      "tags": ["hotel"],
      "note": "Cerca de la estación.",
      "noteEn": "Near the station."
    }
  ],
  "removedPlaceIds": ["ChIJdemoOld"]
}
```

El emisor envía `Content-Type: application/json`, `X-Yuku-Timestamp` con segundos Unix y `X-Yuku-Signature` con `v1=` seguido de Base64 del HMAC-SHA256. La entrada del HMAC concatena `yuku.catalog.v1\n`, los segundos en ASCII, un salto de línea y los bytes exactos del cuerpo. La clave se decodifica de Base64 antes de firmar. El margen para la firma es de cinco minutos. Se rechazan propiedades desconocidas o duplicadas, coordenadas fuera del rango configurado, nombres vacíos e identificadores repetidos o presentes en altas y bajas. El límite es 4 MiB y 5.000 operaciones por lote.

Con `perPlace=true`, la versión se evalúa por identificador de Google y destino. Incluso una baja sin alta previa reserva una versión. El webhook usa la hora de la operación en Supabase y el repaso la del inicio de la consulta. Una entrega atrasada deja intactas las fichas más recientes y procesa las demás. Repetir el mismo contenido con el mismo instante es seguro. El mismo instante con contenido distinto para una ficha produce HTTP 409 y revierte el lote. Tras la primera publicación por lugar se rechazan los envíos del publicador anterior con versión global. Cada lote se aplica en una transacción. Los envíos de Supabase se dividen en hasta 100 fichas por solicitud.

| Respuesta | Acción |
| --- | --- |
| 200 | Revisar `created`, `updated`, `archived`, `protected`, `repeated` y `superseded` (cambios anteriores a la versión vigente). |
| 400, 413, 422 | Revisar estructura, tamaño, identificadores, fechas, tipo y coordenadas. Corregir la fuente antes de reintentar. |
| 401, 503 | Revisar las dos configuraciones de clave de catálogo y el reloj. |
| 409 | Revisar el destino Japón, el modo inicial y el orden de publicación. |
| 429 o errores de servidor | El respaldo diario vuelve a leer Supabase. Para recuperar antes, corregir la causa y ejecutar `yuku_tc.reconcile()` manualmente. |

## Protección y recuperación

- El emparejamiento normal usa destino e identificador de Google. Solo se adoptan registros de las dos importaciones Excel de Yuku o ya gestionados por este flujo. Para filas antiguas sin identificador se exige el identificador de importación compatible y una distancia de hasta 100 metros. Revisar las coincidencias protegidas antes de resolverlas a mano.
- Se conservan el GUID, los paquetes y el nivel de acceso. Las altas usan el mismo nivel Free que la importación Excel. El campo `free` del envío controla el acceso gratuito y por defecto es falso. No se aplica un radio. Cargar lugares en una ciudad nueva no habilita automáticamente esa ciudad en la vista gratuita.
- El archivo lógico excluye la ficha de las consultas generales. Los vínculos ya guardados se conservan. Una actividad asignada mantiene su información en Hoy aunque falte la ficha. La próxima sincronización actualiza la copia descargada, sujeta al acceso vigente.
- Para detener el flujo ejecutar `scripts/travelcompanion/disable.sql` en Supabase y, si hace falta, retirar la clave en la API. Para corregir datos, reparar el origen y publicar una versión posterior. No revertir la migración con fichas archivadas sin revisar el efecto de quitar los indicadores de archivo y de propiedad.
- Los textos de comentario, extra y reserva son editoriales y deben ser aptos para viajeros. No se envían notas operativas, procedencia, itinerarios, PIN, referencias de hoteles de grupos ni identificadores de viajeros.

Ver las [pruebas de visibilidad](plans/yuku-catalog-visibility.md), la [validación del webhook](plans/yuku-catalog-webhook.md) y el [ensayo inicial del catálogo](plans/yuku-catalog-sync.md).
