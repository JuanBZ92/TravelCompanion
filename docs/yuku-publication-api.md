# Publicar un viaje Premium desde Yuku

El botón **Publicar en TravelCompanion** debe pedir al servidor de Yuku que publique la versión que acaba de revisar el operador. Guardar un borrador en Yuku no debe llamar a esta ruta. El cliente móvil verá los cambios al sincronizar. SignalR queda para una entrega posterior.

## Preparación

- Desplegar la API con la migración `20261215112119_AddYukuTripPublications` ya aplicada y con el destino `japon`. El endpoint reutiliza las tablas existentes.
- Generar 32 bytes aleatorios y codificarlos en Base64 estándar con relleno. Guardar el mismo valor en `YukuPublishing__SigningKey` en la API y en `YUKU_PUBLISHING_KEY` en el servidor de Yuku. Mantener claves distintas para pruebas y producción. Sin una clave válida la ruta devuelve 503 y el importador manual sigue disponible.
- La clave da permiso de publicación para la integración Yuku de este entorno. Guardarla únicamente como secreto del servidor. Validar en Yuku que el operador tiene permiso para publicar el viaje. Leer desde su almacenamiento la versión revisada y el vínculo guardado. Evitar aceptar del navegador un viaje arbitrario, el identificador de otra cuenta o una URL de destino.
- Usar HTTPS y el origen de TravelCompanion configurado en el servidor. No registrar el cuerpo, el PIN, la clave ni los encabezados de firma.

## Solicitud

`POST /api/integrations/yuku/v1/trips/publish` con `Content-Type: application/json` y JSON UTF-8. El máximo para `trip` es 2 097 152 bytes y para la solicitud completa 2 098 176 bytes. El objeto exterior solo acepta estos campos en camelCase.

| Campo | Alta | Actualización |
| --- | --- | --- |
| `trip` | Objeto de exportación completo de Yuku | Objeto completo con el mismo `slug` |
| `expectedRevision` | `0` | Última `revision` que devolvió la API |
| `tripId` | Omitido o `null` | UUID de TravelCompanion guardado en Yuku |
| `newPin` | Texto de seis dígitos, nuevo y exclusivo de TravelCompanion | Omitido o `null` |
| `confirmPrimaryHotel` | `true` si hay alternativas y se verificó el hotel principal | Mismo criterio en cada publicación |

Usar el [formato del importador](plans/yuku-json-sync.md). El servidor de Yuku debería quitar el PIN de operador, los códigos, los nombres de grupos y las notas privadas antes de enviar el viaje. Si hay hoteles alternativos, conservar la indicación de que existen, por ejemplo con `altHotels: [{}]`. Si no corresponde mostrar el hotel principal a todo el grupo, separar los itinerarios antes de publicar. Las reservas con varios turnos muestran todos los horarios juntos.

El identificador `slug` debe permanecer estable. El campo `trip.updatedAt` identifica la versión de origen con zona horaria, por ejemplo `2026-11-02T09:00:00.000Z`. Incrementarlo al cambiar el contenido. Mantenerlo intacto al reintentar. Se rechazan versiones anteriores y aquellas que superen en más de cinco minutos la hora del servidor. La precisión de almacenamiento es de microsegundos. Mantener estables los ID de día, lugar y visita. La ausencia de una visita en el nuevo viaje completo implica retirarla de la agenda importada.

## Firma y cliente de ejemplo

El encabezado `X-Yuku-Timestamp` contiene segundos Unix de la solicitud, con una tolerancia de cinco minutos. `X-Yuku-Signature` contiene `v1=` seguido del HMAC-SHA256 en Base64. Se firma el prefijo ASCII `yuku.publish.v1\n<timestamp>\n` seguido de los bytes exactos del cuerpo. Cada `\n` es un salto de línea LF. Serializar el objeto una sola vez. El PIN del viajero y la sesión administrativa no autentican esta petición.

Ejemplo para Node.js en el servidor de Yuku.

```js
import { createHmac } from "node:crypto";

export async function publishTrip(baseUrl, publication) {
  const key = Buffer.from(process.env.YUKU_PUBLISHING_KEY, "base64");
  if (key.length !== 32) throw new Error("Clave de publicación inválida");
  const body = JSON.stringify(publication);
  const timestamp = String(Math.floor(Date.now() / 1000));
  const signature = createHmac("sha256", key)
    .update("yuku.publish.v1\n" + timestamp + "\n", "ascii")
    .update(body, "utf8")
    .digest("base64");

  const response = await fetch(new URL("/api/integrations/yuku/v1/trips/publish", baseUrl), {
    method: "POST",
    redirect: "error",
    headers: {
      "Content-Type": "application/json",
      "X-Yuku-Timestamp": timestamp,
      "X-Yuku-Signature": "v1=" + signature
    },
    body
  });
  const result = await response.json().catch(() => null);
  if (!response.ok || !result?.tripId || !Number.isInteger(result.revision)) {
    const error = new Error(result?.code ?? "publication_failed");
    error.status = response.status;
    error.retryAfter = response.headers.get("retry-after");
    throw error;
  }
  return result;
}
```

Uso desde la acción de publicación, una vez comprobados permisos, hotel y contenido.

```js
const publication = link
  ? { trip, tripId: link.tripId, expectedRevision: link.revision, confirmPrimaryHotel }
  : { trip, expectedRevision: 0, newPin, confirmPrimaryHotel };

const result = await publishTrip(process.env.TRAVELCOMPANION_URL, publication);
// Guardar tripId y revision junto al viaje de Yuku antes de mostrar «Publicado».
```

## Respuesta y recuperación

Un alta devuelve 201. Una actualización o repetición válida devuelve 200.

```json
{
  "tripId": "27db87cd-2594-4f98-bdfd-a2f168be59d8",
  "revision": 2,
  "changed": true
}
```

Guardar el vínculo por viaje de Yuku. Si `changed` es falso, la versión para viajeros no cambió. Tras una respuesta perdida, volver a enviar la misma solicitud con marca temporal y firma renovadas. Para reintentar un alta, conservar de forma segura el mismo PIN hasta confirmar la respuesta. Procesar una publicación a la vez por viaje para evitar sobrescribir el vínculo con respuestas atrasadas.

Para un viaje ya importado manualmente, revisar la exportación vigente en **Viajes → Importar viaje de Yuku**. La vista previa muestra el ID de TravelCompanion y la revisión actual. Vincularlos una sola vez a ese viaje en Yuku. No hace falta volver a confirmar la importación.

| HTTP | Acción en Yuku |
| --- | --- |
| 400, 413, 415 | Corregir el formato exterior, el tamaño o el tipo de contenido. |
| 401 | Verificar clave, hora y bytes firmados. |
| 409 | Frenar y revisar el vínculo, la revisión, el PIN o la versión. Un borrador local, un viaje archivado o códigos compartidos requieren revisión en administración. |
| 422 | Revisar el viaje. Si `code` es `confirm_primary_hotel`, pedir la confirmación del operador. |
| 429 | Esperar el período indicado en `Retry-After`. Hay un límite de 30 solicitudes por IP y minuto. |
| 503 con `integration_disabled` | Configurar la clave del servidor. |
| Otros 5xx o error de red | Reintentar con espera creciente y límite de intentos. Mostrar el fallo si se agotan. |

Los errores generados por el controlador incluyen `code` y `title`. El servidor HTTP o un intermediario pueden devolver otros formatos. No mostrar «Publicado» hasta recibir una respuesta satisfactoria con el ID y la revisión.
