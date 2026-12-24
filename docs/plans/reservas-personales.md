# Reservas personales

| ID | Flujo y criterio de aceptación | Verificación | Estado |
|---|---|---|---|
| RES-01 | Viaje → Reservas → + permite crear en el día elegido o adjuntar un documento. Las carpetas conservan su acción. | `DocsViewModelTests`, `ReservationPresentationTests`, menú en dos idiomas y sesión de solo lectura. | Implementado y probado |
| RES-02 | El editor permite marcar y desmarcar «Tengo una reserva». Una hora exacta por sí sola no confirma nada. | `ItineraryEditorTimeTests`, `DayAgendaTests` y `ReservationPresentationTests`. Con y sin código, franja, hora y etiqueta. | Implementado y probado |
| RES-03 | Itinerario y Reservas muestran el mismo evento. No se pierde el lugar ni se duplica la cita al editar, reintentar o recargar. | `ItineraryBuilderServiceTests` y `ReservationPresentationTests`. Alta, reintento tras perder la respuesta, cambio de hora, conflicto, reapertura y desmarcado. | Implementado y probado |
| RES-04 | El comprobante local opcional se vincula por ID después de guardar. Cancelar o fallar el adjunto conserva la reserva. | `ReservationPresentationTests` y `TripDocumentStoreTests`. Selección, error, cancelación, cambio de viaje y lectura local. | Implementado y probado |
| RES-05 | Se mantienen los permisos Free, las reservas protegidas y el control de sesión y conflictos. | `FreeBuilderTrialTests`, `ItineraryBuilderServiceTests` y `ReservationPresentationTests`. Selección gratuita, días editables, sesión y reservas protegidas. | Implementado y probado |

## Decisiones

El alta usa el editor de itinerario y el día seleccionado. El campo opcional `IsPersonalReservation` distingue marcar, desmarcar y editar sin cambiar la confirmación. La API guarda `TravelerReservation` en la columna de tipo existente. El evento conserva su ID. La marca impide que el planificador lo reemplace. Al desmarcar se elimina el código y se conserva el evento. El archivo sigue disponible en los documentos del dispositivo.

El servidor y la app se deben actualizar juntos, con la API primero. Crear o editar requiere conexión. El comprobante se elige tras guardar y permanece local. La marca registra una reserva que el viajero ya tiene, sin contactar al establecimiento.

## Regresión local del 24 de diciembre de 2026

Base `7f490f50811e4e403750a52fea631e9d7345f831`, incluidos los cambios locales de Explorar. SHA-256 del manifiesto de los 33 archivos de código y pruebas modificados respecto de la base, antes de normalizar finales de línea en Git, `2D27B166DDECF1489C486118631560ABB38249ACAD731AB7FE2D6D9D078CE6D9`. Cada línea del manifiesto contiene el SHA-256 en mayúsculas, dos espacios y la ruta relativa, ordenada con PowerShell sobre Windows.

Se ejecutó `dotnet test` con `-c Release --verbosity minimal`, artefactos aislados por proyecto, paquetes locales y colecciones de xUnit secuenciales.

| Proyecto | Pasaron | Fallaron | Omitidas |
|---|---:|---:|---:|
| TravelCompanion.Mobile.Tests | 1597 | 0 | 0 |
| TravelCompanion.Api.Tests | 875 | 0 | 1 |
| TravelCompanion.Shared.Tests | 124 | 0 | 0 |

La API usó PostgreSQL 17 temporal en loopback. La primera corrida completa no encontró seis archivos de referencia de TravelChat al redirigir los artefactos. Se copiaron los originales del repositorio a la salida aislada y se repitió la suite completa sin regenerarlos. Se omitió únicamente la importación opcional que requiere el archivo privado `YUKU_NOVEMBER_JSON`.

## Compilación y prueba nativa

- Android Release x64, `dotnet build` con `-f net10.0-android -r android-x64 -c Release -p:TravelCompanionInternalTesting=true -p:AndroidPackageFormats=apk -p:ApplicationVersion=166`. Cero errores y 248 advertencias XC0025. APK interna de emulador con SHA-256 `A87B602A774A828A9623EB12DA463A50BD3114820EDDD33994B0F83134E5117F`.
- En el emulador Android con datos sintéticos, interfaz en inglés y API simulada local, se verificó un evento a las 15 sin reserva. Se marcó desde Editar evento y se abrió su detalle desde Reservas con el código ingresado. El primer PATCH conservó un solo evento.
- Desde el segundo día se creó una reserva sin código, con título largo y PDF. La fecha coincidió, el selector se abrió después del POST y el documento quedó disponible sin conexión. El itinerario mostró el ícono y la etiqueta de confirmación. Al desmarcar, el segundo PATCH conservó el ID y los dos eventos. Solo quedó la primera reserva en la lista y el PDF siguió en documentos.
- iOS arm64 superó `dotnet build -f net10.0-ios -c Release -t:Compile --no-restore -p:RuntimeIdentifier=ios-arm64` tras restaurar. Sin firmado ni ejecución en iPhone. No se validó en un Samsung físico, con letra ampliada, TalkBack ni contra un servicio desplegado.
