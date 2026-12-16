# Backend Contracts

## Trip preparation and editorial review (October 2026)

- `GET /api/mobile/trips/{tripId}/preparation` returns four `{ key, completed, revision }` items. Supported keys: `transport`, `accommodation`, `reservations`, `travel-documents`. Missing stored items are pending at revision zero.
- `PUT /api/mobile/trips/{tripId}/preparation/{key}` accepts `{ completed, expectedRevision }`. Returns the saved item, 409 with the current item on a stale revision, 400 for unsupported keys/negative revisions and 401 for an unauthorized trip. Repeating the current desired state is a no-op. Changes never create bookings or modify itinerary permissions.
- Both routes require the active session's owned, published trip and a non-deleted user, including Free sessions. Data follows the trip when the account is linked. Account deletion removes checklist rows; trip deletion cascades. Mobile caches read-only state offline and requires a connection for changes.
- `RecommendationDto` adds optional `editorialReviewedOn` (ISO date) and `sourceUrl`. Older clients can ignore them. No date means unreviewed; dates older than 90 days trigger an editorial refresh notice, not a live-availability assertion. Only administrators assign dates after verifying an HTTPS source.
- `POST /api/mobile/pass/redeem` now applies `PinLogin` rate limiting (429 with existing retry guidance) and returns 409 for a concurrently claimed/changed grant. Successful responses remain unchanged.
- Email code delivery returns 503 for upstream network failures/timeouts. Failed challenges are invalidated so subsequent requests can retry delivery, subject to the existing rate limits.
- New consent-controlled analytics events: `trip_preparation_viewed` and `trip_preparation_updated`; no checklist contents or document names are included.

## Free policy compatibility (September 2026)

- `PinLoginRequestDto.SupportsPersistentFree` is optional and defaults to `false`. The new mobile client sends `true`; old clients and existing accounts keep the timed policy.
- `TrialAccessStatusDto.FreePolicy` adds `TimedTrial = 0` and `PersistentFree = 1`; `DayImprovementsRemaining` reports the independent day-improvement quota. Existing fields remain available.
- Persistent Free grants can be `Editing` with null editing/draft expiry timestamps. Clients must use the policy and access state, not require an expiry for this policy. Revoked or inactive grants remain blocked.
- `FreePreview:PersistentFreePercent` defaults to zero. Assignment is persisted on new compatible accounts; changing the percentage does not reassign existing grants.
- Analytics stores `FreePolicyVariant` independently from `PaywallVariant`, resolved by the server. The paywall uses the single `contextual-v2` copy variant during this experiment.
- No document-upload endpoint was added. Personal attachments are encrypted device-local files. See [release sequencing and limitations](launch-value-cycle.md).

## Production-Critical Endpoints

These endpoints should be covered by smoke tests and contract regression tests before production deploys:

- `GET /health`: public liveness check.
- `POST /api/auth/login`: mobile session creation.
- `GET /api/destinations`: public destination catalog.
- `GET /api/recommendations`: authenticated trip-session recommendation catalog.
- `GET /api/recommendations/tags`: authenticated trip-session canonical tag catalog.
- `GET /api/mobile/free-map/cities`: cities enabled for a `FreeMapPreview` session.
- `GET /api/mobile/free-map/{citySlug}`: exact catalog positions with details only for the free selection.
- `GET /api/packages`: public/package-aware package catalog.
- `GET /api/mobile/bootstrap`: authenticated mobile bootstrap payload.
- `GET /api/mobile/discover`: authenticated discover payload.
- `GET /api/mobile/recommendations/{id}`: authenticated recommendation detail payload.
- `GET /api/me/schedule`: authenticated user schedule.
- `GET /api/me/travel-preference-profile`: authenticated preference profile read.
- `PATCH /api/me/travel-preference-profile`: authenticated preference profile update.
- `POST /api/ai/travel-chat`: authenticated assistant entry point.
- `POST /api/ai/save-itinerary-item`: authenticated itinerary save action.

Smoke testing is implemented in `scripts/SmokeTest-Api.ps1`.

## Authenticated Recommendations Endpoint

```http
GET /api/recommendations?destinationSlug=japon&page=1&pageSize=50
```

The session determines which published Yuku places are eligible. Free and read-only Builder sessions see the Free selection. A blocked Free map marker carries real coordinates and an opaque key. Unpublished items are excluded for every access mode.

The [places service](yuku-catalog.md) reads Supabase directly. Both `GET /api/mobile/bootstrap` and `GET /api/mobile/sync-state` include `catalogAvailable`. On false, retain only the last authorized catalog for the current scope and process itinerary and session updates. Compare catalog fingerprints for inequality, regardless of magnitude. Catalog-only requests can return `503` with code `catalog_unavailable`.

## Mobile Recommendation Detail Endpoint

```http
GET /api/mobile/recommendations/{id}
Authorization: Bearer <token>
```

Returns the full recommendation payload only when the authenticated user is entitled to that recommendation. Locked or missing recommendations return `404` so the API does not reveal whether protected content exists.

`GET /api/mobile/discover` and `GET /api/mobile/bootstrap` return recommendation summaries for list/map rendering. The full editorial description should be loaded from this detail endpoint when the user opens Details.

The detail response includes the signed-in user's `isFavorite` flag. Idempotent `PUT` and `DELETE` requests to `/api/mobile/recommendations/{id}/favorite` return 204. Adding requires access to the place. Removing only affects the current user's reference and works during a catalog outage.

## Recommendation Tags Endpoint

```http
GET /api/recommendations/tags?destinationSlug=japon
```

Returns the canonical tag catalog generated from recommendation categories and tags:

```json
[
  {
    "tag": "culture",
    "displayName": "Culture",
    "aliases": ["cultura", "cultural"],
    "recommendationCount": 12,
    "isCategory": true
  }
]
```

The assistant uses the same catalog to resolve preference edits such as `evitar cultura`, `sin baños termales`, or `avoid history` into canonical `Dislikes` values.

## Travel Chat Endpoint

```http
POST /api/ai/travel-chat
```

## Request

```json
{
  "message": "Qué puedo hacer antes de mi reserva?",
  "conversationId": "abc123",
  "city": "Rome",
  "date": "2026-09-12",
  "currentLocation": {
    "latitude": 41.9028,
    "longitude": 12.4964
  },
  "locale": "es-ES",
  "guidedAction": { "action": "recommend" },
  "criteria": {
    "category": "food",
    "priority": "budget",
    "budget": "low"
  }
}
```

## Response

```json
{
  "conversationId": "abc123",
  "message": "Tenés 2 horas libres antes de la cena. Te recomiendo una caminata corta y un aperitivo cerca.",
  "intent": "plan_between_reservations",
  "cards": [
    {
      "type": "recommendation",
      "title": "Aperitivo cerca del restaurante",
      "subtitle": "15 minutos caminando",
      "description": "Una opción liviana antes de la cena.",
      "startTime": "18:30",
      "endTime": "19:30",
      "estimatedCost": "medium",
      "distanceKm": 1.1,
      "walkingMinutes": 15,
      "whyItFits": [
        "Está cerca de tu próxima reserva",
        "Encaja con tu presupuesto medio",
        "No exige caminar demasiado"
      ],
      "warnings": [],
      "recommendationId": "rec_123",
      "reservationId": null
    }
  ],
  "suggestedReplies": [
    "Algo más barato",
    "Algo con menos caminata",
    "Guardar este plan"
  ],
  "missingContext": null,
  "guidedQuestion": null,
  "criteria": {
    "category": "food",
    "priority": "budget",
    "budget": "low"
  }
}
```

Guided actions and options use stable codes rather than localized labels. Categories are `food`, `relax`, `culture`, `walk`, `dance`, `nature`, `shopping`, `viewpoint`, and `nightlife`. The mobile flow asks for category, budget, and maximum walking distance in that order. Sending `guidedAction.action = alternative` keeps the criteria and excludes all recommendations already shown in the conversation.

### Ventana opcional: «Tengo un rato libre»

`POST /api/ai/travel-chat` admite tres campos aditivos y opcionales en `criteria`: `windowStartsAtLocal`, `windowEndsAtLocal` y `windowTimeZoneId`. Los constructores y campos anteriores se conservan; cuando no se envía una ventana, sigue vigente el flujo anterior. La ventana se utiliza con `guidedAction.action = recommend` o `alternative`; no convierte `full_day` en una planificación temporal, pues esa acción mantiene su tratamiento independiente de los criterios.

Ejemplo sintético, sin ubicación personal ni identificadores de una cuenta:

```json
{
  "message": "Tengo un rato libre",
  "conversationId": null,
  "city": "Tokyo",
  "date": "2026-10-20",
  "currentLocation": null,
  "locale": "es-ES",
  "operationId": "11111111-1111-4111-8111-111111111111",
  "guidedAction": { "action": "recommend" },
  "criteria": {
    "category": "culture",
    "budget": "medium",
    "maxDurationMinutes": 90,
    "windowStartsAtLocal": "2026-10-20T14:00:00",
    "windowEndsAtLocal": "2026-10-20T15:30:00",
    "windowTimeZoneId": "Asia/Tokyo"
  }
}
```

Enviar los tres campos juntos. Los límites son horas de pared de la zona del viaje, sin `Z` ni desplazamiento UTC; en .NET deben ser `DateTimeKind.Unspecified`. Ambas fechas deben coincidir con el día solicitado, el final debe ser posterior al inicio y el intervalo inicial no puede superar 120 minutos. El cliente ofrece 30, 60, 90 y 120 minutos; estos valores de interfaz no son una restricción adicional del contrato. `windowTimeZoneId` debe coincidir con la zona almacenada del viaje. Horas inexistentes o ambiguas por cambio de horario, zonas inválidas, campos incompletos, días pasados o intervalos ya vencidos producen una respuesta sin tarjetas con `missingContext.field = time_window`. Un viaje no disponible para el día puede devolver el contexto `date` antes de validar la ventana.

El viaje se resuelve desde la sesión autenticada: debe pertenecer al usuario, estar publicado y no archivado. Una ventana requiere exactamente un viaje válido; no mezcla reservas de viajes solapados. El backend transforma a la zona del viaje las horas reales de las reservas, descarta la ventana si comienza durante un compromiso fijo y recorta su final al próximo compromiso. Si el día es hoy, el inicio anterior a la hora actual se adelanta al siguiente minuto. Se consideran compromisos los elementos con hora exacta y las reglas actuales de propietario/flexibilidad; los placeholders flexibles no bloquean el rato. El alojamiento bloquea una hora de check-in, no toda la estancia. Una reserva sin hora final usa su duración almacenada o 60 minutos; una hora final nocturna sin fecha final explícita puede pertenecer al día siguiente. Estos márgenes sirven para organizar sugerencias, no para certificar disponibilidad.

Las ideas pasan por el catálogo y los permisos existentes, preferencias, ranking determinista y exclusión de recomendaciones ya guardadas ese día. `alternative` conserva además la exclusión de las recomendaciones anteriores del mismo contexto de conversación. Después del ranking, cada idea debe tener duración positiva y caber individualmente junto con la ida estimada y un margen de retorno; cuando hay un próximo compromiso dentro del límite, se usa su ubicación para estimar ese retorno. Si faltan coordenadas, se aplican márgenes estimados; no se consulta una ruta en vivo. Sin GPS, el flujo continúa y no aplica el filtro opcional de distancia a pie desde una ubicación desconocida. Las tarjetas representan alternativas independientes, no una ruta que combine todas. `startTime` y `endTime` se expresan en la zona del viaje y los avisos aclaran que duración, traslado y horarios requieren comprobación: no garantizan apertura, llegada ni una reserva.

El recorrido exprés pregunta primero el interés y después la zona. Los criterios aceptan también `nearReservationId` (UUID opcional) y `excludedRecommendationIds` (lista opcional de UUID; omitida o `null` equivale a una lista vacía). Ambos se omiten al serializar criterios antiguos, para conservar su huella de idempotencia. El primero identifica el próximo plan con hora exacta y coordenadas válidas de hoy, en la zona del viaje. El backend vuelve a resolverlo desde el viaje del usuario autenticado, ordenando por inicio, prioridad de compromisos en empates e identificador. Un ancla privada, de otro viaje o fecha, vencida o que ya no es la próxima produce `missingContext.field = area`, sin revelar información de ese plan. Su ubicación se usa exclusivamente para buscar cerca: `currentLocation` continúa representando la posición real opcional del usuario. La ida se calcula desde esa posición; si falta, se muestra que es desconocida y se mantiene el margen estimado, sin afirmar que el viajero ya esté en su próxima actividad. El filtro de distancia a pie puede aplicarse desde el ancla elegida aunque no haya GPS.

La lista explícita de exclusiones contiene las ideas visibles y el historial completo del recorrido, sin depender del límite de la caché antigua de conversación. Para este flujo se excluyen también alias del mismo lugar por título normalizado o identificador del proveedor, y se evita duplicarlos dentro de una respuesta. Una petición inicial devuelve hasta dos opciones reales. `guidedAction.action = alternative` junto con `guidedAction.recommendationId` devuelve como máximo un reemplazo; el móvil mantiene las otras tarjetas y añade la nueva al historial. Una alternativa agotada no sustituye ni borra la tarjeta anterior. Las nuevas propiedades son opcionales y no modifican los endpoints ni requieren migración.

Las opciones exprés y sus explicaciones se construyen de forma determinista desde el catálogo y las preferencias elegidas. No esperan una llamada al modelo cuyo texto no se usaría; el chat libre conserva su integración actual con IA.

Se mantienen autenticación, fechas y catálogo gratuitos, acceso del pase y cuotas actuales del Assistant. La ventana no concede permisos ni una cuota nueva. Un reintento debe conservar el mismo `operationId` y el pedido completo, incluidos conversación, fecha, coordenadas y criterios: el lease de cuota se identifica por la operación y la huella del contenido. Un resultado útil consume una consulta; el reintento exacto no consume otra. Cambiar el contenido genera una identidad distinta a efectos de cuota. Una ventana inválida o una respuesta sin ideas cancela el lease y no consume una consulta exitosa. Las respuestas existentes de cuota/acceso (`daily_limit`, `upgrade_required`) siguen vigentes. Pedir, ajustar o cancelar sugerencias nunca crea ni modifica reservas; guardar requiere la acción explícita y los controles actuales de `save-itinerary-item`.

Publicar primero el backend que valida estos campos y después el cliente que ofrece el flujo. Un servidor anterior puede ignorar campos JSON desconocidos y devolver sugerencias sin respetar la ventana; esa combinación no está soportada. Si se revierte el backend, desactivar el flujo de ventana en el cliente o mantener una API compatible. No requiere migraciones PostgreSQL.

`guidedAction.action = full_day` requests a complete five-slot day. `guidedAction.optionId` is a per-request opaque seed so retries return the same selection while a new request can produce another combination. The response uses distinct real catalog recommendations at 09:00 (coffee), 10:30 (morning visit), 13:00 (lunch), 16:00 (afternoon outing), and 19:30 (dinner). When the accessible catalog cannot fill a suitable slot, the response returns fewer cards and says so instead of inventing a place. Budget, walking distance, access permissions, and the selected interest remain server-enforced.

If the authenticated user does not have minimum preference context, the chat returns no cards and sets `missingContext`:

```json
{
  "conversationId": "abc123",
  "message": "Antes de proponerte un plan necesito guardar al menos tus intereses, presupuesto y ritmo de viaje.",
  "intent": "plan_between_reservations",
  "cards": [],
  "suggestedReplies": ["Guardar intereses", "Definir presupuesto", "Definir ritmo", "Completar preferencias"],
  "missingContext": {
    "field": "preferences",
    "message": "Antes de proponerte un plan necesito guardar al menos tus intereses, presupuesto y ritmo de viaje.",
    "suggestions": ["Guardar intereses", "Definir presupuesto", "Definir ritmo", "Completar preferencias"]
  }
}
```

The mobile client renders this `preferences` response as the direct category → budget → distance selector and does not render the same message again as an Assistant bubble.

Saving a plan is not performed by chat text. The MAUI app must ask the user for confirmation and then call the explicit backend action:

```http
POST /api/ai/save_itinerary_item
```

```json
{
  "recommendationId": "33333333-3333-3333-3333-333333333301",
  "date": "2026-10-06",
  "startsAt": "11:00:00",
  "endsAt": "12:30:00"
}
```

The model must not say an itinerary item was saved. Only a successful `SaveItineraryItemResponse.saved = true` confirms the save.

Preference profile endpoints:

```http
GET /api/me/travel-preference-profile
PATCH /api/me/travel-preference-profile
```

`PATCH` accepts partial `TravelPreferenceProfilePatchDto` values for interests, food preferences, dietary restrictions, budget level, travel pace, dislikes, tourist-trap avoidance, and max walking minutes.

The chat endpoint also handles deterministic assistant intents without asking the model:

- `view_schedule`: messages such as `Ver mi agenda` return a schedule summary for the requested date, scoped to the owned, published, non-archived trip selected in the authenticated session. Overlapping trips are never combined. Legacy sessions without a selected trip work only when exactly one valid trip matches; otherwise the response requests `trip` context. Client-supplied guided trip IDs do not override this context. Distinct reservations remain distinct even if their titles and times match. Ongoing reservations do not repeat a previous day's start time; the last day uses the recorded end time, including hotel check-out. The summary shows five entries and counts the remaining reservations in that same trip.
- `view_preferences`: messages such as `Ver mis preferencias` return the current preference profile.
- `update_preferences`: explicit preference edits such as `Prefiero presupuesto bajo y ritmo tranquilo` or `evitar culture` first return a confirmation prompt. The backend stores the pending patch on the chat conversation and only persists it after an affirmative reply. If the user rejects the change, the pending patch is cleared; planning requests can still use the detected preference as one-off context without modifying the profile.
- `help`: messages such as `Que puedo pedirte` describe the assistant capabilities. This does not require a completed preference profile.
- Unsupported free text returns `missingContext.field = assistantCommand` with guided suggestions instead of treating the assistant as an open chat.

Date requests inside chat text are supported for planning prompts, for example `Proponeme planes para 2026-10-08`, `Proponeme planes para el 8 de octubre`, or `Proponeme planes para mañana`. The backend resolves that date before loading schedules and recommendations.

Card actions can include a `recommendationId` in the chat text, for example `Reemplazar 33333333-3333-3333-3333-333333333301` or `Algo con menos caminata que 33333333-3333-3333-3333-333333333301`. The backend excludes that recommendation when ranking the next response if alternatives are available.

## Suggested C# DTOs

```csharp
public sealed record TravelChatRequest(
    string Message,
    string? ConversationId,
    string? City,
    DateOnly? Date,
    GeoPointDto? CurrentLocation,
    string? Locale,
    GuidedTravelActionDto? GuidedAction,
    GuidedPlanCriteriaDto? Criteria
);

public sealed record TravelChatResponse(
    string ConversationId,
    string Message,
    string Intent,
    IReadOnlyList<TravelCardDto> Cards,
    IReadOnlyList<string> SuggestedReplies,
    MissingContextDto? MissingContext,
    GuidedQuestionDto? GuidedQuestion,
    GuidedPlanCriteriaDto? Criteria
);

public sealed record TravelCardDto(
    string Type,
    string Title,
    string? Subtitle,
    string? Description,
    string? StartTime,
    string? EndTime,
    string? EstimatedCost,
    double? DistanceKm,
    int? WalkingMinutes,
    IReadOnlyList<string> WhyItFits,
    IReadOnlyList<string> Warnings,
    string? RecommendationId,
    string? ReservationId)
{
    public IReadOnlyList<string> Tags { get; init; } = [];
}
```

## Improve day and replace events

`GET /api/ai/day-personalization` returns `Enabled`, `FreeTrialAvailable`, and the current preference profile for the signed-in traveler. `ProductFeatures:PersonalizedDayEnabled` gates the personalized flow and can be disabled through configuration during rollout. The access response also includes `TrialAccessStatusDto.PersonalizedDayTrialAvailable`.

For a personalized request, `POST /api/ai/travel-chat` keeps `GuidedAction.Action = "full_day"` and sets optional `PlanningMode = "personalized"`, `TripId`, `ExpectedRevision`, and `Criteria` with `TravelPace` (`relaxed`, `balanced`, `efficient`), up to three `Interests`, and `Budget` (`low`, `medium`, `high`). Requests without `PlanningMode` keep the basic behavior. The server verifies the selected trip and revision, applies the day-only preferences while retaining dietary restrictions, and ranks authorized catalog entries. Each proposal contains up to 3, 4, or 5 new ideas by pace, independent of the number of saved events. There is no daily capacity limit on saved plans; these period-only ideas may coexist with other plans and bookings. A useful proposal consumes one existing improvement result. Free has one personalized result per account within that quota, recorded in `AppUsers.PersonalizedDayTrialUsedAtUtc`; cancelled and empty results do not consume it. Paid uses the existing shared daily quota.

Personalized cards remain `IsDayPlan`/`IsPeriodOnly` and are saved individually through `POST /api/ai/save-itinerary-item` with `ExpectedTripId` and `ExpectedRevision`. A stale revision requires regeneration. The client preserves the date and criteria when the server returns `upgrade_required`, so activation can resume the request. Analytics compare `day_improvement_*` with `personalization_*` events only for consented accounts; demos and internal accounts are excluded.

Day-plan cards may include an optional `PeriodKey` (`morning`, `midday`, `afternoon`, `night`). The mobile client lets the traveler change it for a new flexible suggestion and passes it as optional `SaveItineraryItemRequest.PeriodKey`. The server stores that chosen block independently of `StartsAt`, creating a day block for older trips when needed. For flexible plans with an explicit period, `StartsAt` is normalized to the block's internal sort placeholder, never presented as an exact time. Requests without `PeriodKey` retain time-based assignment for compatibility. Replacing a saved plan retains its existing block. A flexible period label is not an exact time.

`GuidedAction.Action = "full_day"` requires `Date` and ignores saved preferences, conversation filters, and submitted `Criteria`.
It proposes new ideas for a morning café, a morning visit, lunch, an afternoon visit, and dinner, including moments with existing plans.
Existing events, reservations and flights remain unchanged. New ideas are period-only alternatives; their internal placeholder times do not claim availability. Itinerary warnings help travelers review their choices after saving.
Recommendations already used in the trip are excluded. An unavailable category stays empty rather than being replaced by an unrelated activity.

A full day still returns `Intent = "day_plan"` with new recommendation cards. The response no longer asks travelers to select existing events before generating ideas.
Explicit replacement requests may still send selected reservation IDs in `GuidedAction.ReplaceReservationIds`.
Only flexible, traveler-owned events created by Travel Assistant on the requested date can be replaced; confirmed reservations cannot be replaced through this flow. The backend identifies existing assistant saves by their persisted `SourceName` (`Travel Assistant`). Items created from the itinerary's add action or the map are protected, including legacy items marked flexible. The traveler create endpoint sets `FixedByTraveler`; updates preserve assistant origin and existing protection instead of accepting client flexibility changes. The mobile editor no longer exposes a planning-status selector.
Each `ScheduleItemDto` includes `CanAdapt`, computed with that same server policy. The client shows **Adaptar mi día** only when the selected date has at least one eligible item; a missing field in older responses defaults to `false`.

Curated premium sessions (including demo PIN 2222) remain read-only. They cannot add, edit, delete, or save replacements through the API; the mobile app hides itinerary add actions, map add actions, and Improve Day for these sessions.
Batch replacement leaves both adjustment fields unset and does not use preferences.

For one event, optional `DistanceAdjustment` accepts `closer` or `farther`, and optional `BudgetAdjustment` accepts `cheaper` or `dearer`.
Both filters apply together. Distance compares the longest known transfer to the immediately preceding and following plans, and price compares known catalog price levels against the original event.
With both fields omitted, the server selects a random compatible alternative. Missing reference coordinates, unknown prices, or no matching candidates never relax an explicitly selected constraint.

Day-plan cards set `IsDayPlan`. Replacement cards carry the original `ReservationId` and `ReplacesRecommendationId`.
Transfers exceeding 2 km in a straight line set `HasLongTransfer` and include a warning naming the adjacent plan; these are estimates, not route distances.
The client offers a closer replacement from that warning.

The existing itinerary-save request accepts optional `ReplaceReservationId` and `ExpectedRecommendationId`.
The server validates ownership, date, editability, catalog access, and the expected original recommendation before replacing the event in place.
Its ID, ordering, and start time remain stable. Each replacement saves atomically; the client reports partial batch success and keeps failed alternatives available for retry.
`ClientMutationId` remains stable across retries of one card. Existing clients can omit the new fields.

## Server-side AI configuration

The MAUI app must keep calling only `POST /api/ai/travel-chat`. OpenAI is configured only in the backend:

```json
{
  "OpenAI": {
    "Enabled": true,
    "Model": "gpt-4o-mini",
    "MaxOutputTokenCount": 500
  }
}
```

Do not store `OpenAI:ApiKey` in source control. For local development, use user secrets from the API project:

```powershell
dotnet user-secrets set "OpenAI:ApiKey" "<server-side-api-key>" --project src\TravelCompanion.Api\TravelCompanion.Api.csproj
```

For deployed environments, provide the same key through the platform secret store or an environment variable such as `OpenAI__ApiKey`.

### Full-day proximity and selected replacements

`GuidedAction` with `Action = full_day` retains backward compatibility. Eligible recommendations still pass catalog/free access filters and exclude recommendations already used on the trip. Selection uses seeded randomness unless the user explicitly requests `closer`; that request filters for an improvement and prioritizes the shortest adjacent transfer within the existing city/category preferences.

`ReplaceReservationIds` selects editable events. Optional `DistanceAdjustment` (`closer`, `farther`) and `BudgetAdjustment` (`cheaper`, `dearer`) apply together to each selected event. Distance compares adjacent events; budget compares known price levels. No compatible alternative leaves that event unchanged. Mobile exposes these options together on the selection screen for both single and multiple replacements.

Unsaved suggestions can request an alternative with `GuidedAction.RecommendationId` and `DraftDayStops`, a maximum of five unique `{ recommendationId, startsAt, reservationId? }` entries from the displayed day. The target must appear in that context. All catalog information, coordinates and prices are resolved by the backend using the same access-filtered candidates; draft IDs cannot bypass catalog access. Optional reservation IDs must identify editable events owned by the user on that day and at that time. Saved-event replacements can also include draft neighbours for distance context, without setting `RecommendationId`.

The response contains only the proposed replacement. Draft recommendations are excluded from alternatives. A pending replacement of a saved event retains its original `ReservationId` and `ReplacesRecommendationId` for save-time concurrency checks. Searching never writes itinerary reservations. The mobile app replaces the displayed card in place; the existing save endpoint commits it only when the user chooses **Save to Today** or **Save change to Today**. No alternative or a failed request preserves the current card.

Morning visits and afternoon stops prioritize non-food candidates. If none remain after access, duplicate and explicit replacement filters, Food candidates are eligible as fallback. Free uses the curated free selection. Paid access retains its catalog permissions. Period-only morning visits at 10:30 remain morning visits even when their recommendation is Food.

Free map previews show eligible published markers in the selected enabled city. `FreeRadiusKm` is retained as zero for compatibility. A locked pin contains an opaque key, its stored coordinates and a locked state. Only `IsFreePreview` places include recommendation details. The app offers the pass when a locked pin is tapped. A withdrawal removes the pin for every access mode.


### Reservation reminders

`GET /api/notifications/reminders?locale=es|en` requires a traveler session (including Free). Returns `ReservationReminderDto[]` for the selected owned published non-archived trip, sorted by UTC delivery time, maximum 60. Each entry contains stable `id`, `reservationId`, `notifyAtUtc`, localized `title` and `body`. No selected trip or no eligible future reservations returns `[]`; unauthenticated calls return 401. Exact confirmed reservations, flights and lodging check-in generate notifications 180/45 minutes before start, using reservation timezone then trip timezone. Clients replace their scheduled snapshot only after a successful response and clear it on logout/scope change. Local permissions are required; this does not register push tokens or send FCM/APNs messages.

Vuelos y check-in con hora exacta también reciben un aviso 24 horas antes; las reservas comunes mantienen solo 180/45 minutos. Los avisos cuyo momento ya pasó no se envían retroactivamente.

Cambios de ciudad: se comparan días consecutivos del itinerario. Si cambia la ciudad, se programa un aviso de preparación a las 09:00 del día anterior en la zona del viaje, sin inferir hora de salida. El DTO usa `reservationId: null`, `tripDayId` y un ID estable `city-change-{dayId}`. Editar/eliminar el cambio lo reemplaza/cancela en la siguiente sincronización.

### Personal Journal

`GET /api/mobile/trips/{tripId}/journal` and `PUT /api/mobile/trips/{tripId}/journal/{activityId}` require an authenticated session for the selected owned, published trip. They do not require itinerary editing or a paid pass. The PUT accepts `{ notes, expectedRevision, mutationId }`, with at most 2000 characters. It returns `{ saved, entry }`; an outdated revision returns HTTP 409 with `saved: false` and the server entry. A repeated mutation ID returns its result while current; older replays cannot overwrite a newer revision. A new note starts at expected revision 0. Missing activities cannot create notes, but existing memories of deleted activities remain editable.

`JournalNoteDto` contains activity/trip IDs, title/city/date snapshot, personal notes, revision and updatedAt. No confirmation codes or document references are returned. Photos remain private to the client device and are never uploaded by these endpoints.

`AddPersonalJournal` is additive and backfills traveler-owned personal notes, excluding empty text, assistant placeholders and matching catalog descriptions. The unique key is user/trip/activity. Activity deletion has no cascade; trip/user deletion does. The account soft-delete workflow explicitly erases Journal notes.

Legacy itinerary create/update/delete synchronizes personal notes into Journal. Journal writes mirror traveler-owned notes back into the legacy reservation and advance the trip revision to protect old editors; protected reservation data is unchanged. New itinerary mutations can pass optional `preservePersonalNotes: true` when notes are edited through Journal separately. Omitted values preserve old-client behavior.

On successful anonymous-account linking, the verification response includes optional `linkedFromUserId`. Journal notes move with the owned trips in the same backend transaction. The mobile client uses that explicit result (not ordinary account switching) to transfer the current trip's local notes/photos before replacing the session.
