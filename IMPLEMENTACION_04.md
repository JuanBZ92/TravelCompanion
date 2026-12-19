# Beta interna · Registro de implementación

Base `b63a09f49ab51fe7f69bb11011678a900fdb2670`, 17 de diciembre de 2026. [Plan](PLAN_MEJORAS_04.md) y [matriz previa a los cambios](VERIFICACION_04.md).

El árbol inicial contenía informes locales anteriores, el trabajo de Figma parcialmente preparado en el índice y un PDF. Quedan fuera de estos cambios. ADB sin teléfono conectado y sin AVD configurado al inicio.

## Alcance y decisión

- **Pruebas locales de ingeniería habilitadas** con datos sintéticos, PostgreSQL descartable, Free sin cuenta y suscripciones simuladas. El acceso se decide en servidor. No hay cuentas reales ni versiones publicadas que migrar.
- **Distribución por HTTPS retenida**. Hacen falta cartografía en equipo físico, entorno de beta aislado, CI y artefacto del mismo SHA, autorización y validación remota, además de la sesión independiente. La compilación de ensayo usa un dominio reservado.
- **Places real apagado y sin validar**. La búsqueda manual puede terminar en carga manual. El planificador automático usa exclusivamente YUKU.
- La [matriz](VERIFICACION_04.md) conserva los 36 criterios registrados antes de editar el producto. Su versión inicial está en `artifacts/beta04/initial-checklist.md`, SHA-256 `0B5569E47664E85E03EC58EAE98BF23039BC8C697B667A4684B99246953B1D34`. Las rutas de evidencia local que siguen son relativas a `artifacts/beta04/`. Los binarios, logs y capturas no se incorporan a Git. La evidencia histórica de la ronda 03 sirve de referencia.

## B04-01 · Laboratorio

Se midió primero la base y se reservó el único entorno disponible, un AVD temporal Android 16 API 36, 1080 × 2400 a 420 dpi, zona Europe/Paris. Android de revisión en Release con ADB inverso a 127.0.0.1:5289. La API en InternalReview admite PostgreSQL local, sin proveedores reales, ventas, IA remota, correo ni entregas. La configuración con `InternalTesting__Enabled=true` y `InternalTesting__BetaPins__{V7,V14,V21,Control}` usa cuatro titulares separados. Los PIN se generaron al iniciar cada laboratorio y no forman parte del informe. Se rechazan orígenes ajenos y se mantiene Free sin cuenta. Se cubrieron también sesión y pase vencidos, revocado y solo lectura en servidor.

- [Datos v1](src/TravelCompanion.Api/Services/InternalBetaCatalog.cs) bajo `InternalTesting__BetaCatalog=true`. 196 entradas, seis barrios, cuatro hoteles, cuatro puntos gratuitos, Osaka solo de pago y dos Mirador QA distinguibles por ID. Inventario `journey/catalog-v1.csv` con SHA-256 `40A91A279BE26D77CCE3209B164CAF2F004141C26F580B84F3FD733F29E84A01`. Se mantienen los conjuntos de 0, 3 y 123 y el caso de Osaka sin oferta.
- [Pruebas de entorno](tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.BetaEnvironment.cs). Alta explícita y atómica, aislamiento, rechazo de reactivación y alcance de los marcadores. Un PIN pago de cuatro dígitos comprueba que la longitud no determina el permiso. Se usaron bases de prueba independientes en las suites. Los perfiles Android se separaron por titular y reinstalación.

## B04-02 y B04-03 · Mapa, ubicación y búsqueda

- La base volvía a preguntar por ubicación después de denegarla. Se reprodujo en `baseline/03-location.png`, `baseline/04-denied.png`, `baseline/05-screen.png` y `baseline/06-repeat.png`. [LocationService](src/TravelCompanion.Mobile/Services/LocationService.cs) separa acceso pasivo y acción explícita. Agenda y chat consultan pasivamente. El servicio serializa la solicitud, vuelve a comprobar el permiso y ofrece ir a Ajustes si corresponde. [Pruebas con plataforma simulada](tests/TravelCompanion.Mobile.Tests/LocationServiceTests.cs) para solicitudes, concurrencia, revocación y servicio deshabilitado.
- Mapa, hoteles y editor diferencian búsqueda vacía de error de catálogo. Un acierto autorizado en una ciudad corta la salida externa. Con cero resultados confirmados y acceso vigente, la prueba manual usa un doble de Places. Se conserva origen, ID y ciudad, se invalidan búsquedas tardías y se permite alta manual. Ver `PlaceAutocompleteTests`, `FreeMapViewModelTests` y [autocompletado HTTP](tests/TravelCompanion.Api.Tests/BuilderSetupEndpointTests.Autocomplete.cs). El mapa preserva la restricción del nombre y la prioridad del punto gratuito. Los tests de selección no verifican la posición visual del panel sobre cartografía.
- MAP-01 y MAP-02 siguen necesitando teléfono, red y autorización de Maps para cada pareja paquete/firma. Repetir toque directo libre y restringido, contiguos, cambio de ciudad, flechas, cierre y recuperación con ES/EN × 100/150 %. BUS-04 necesita además autorización expresa de consumo, credencial restringida en servidor, presupuesto y corte. El perfil aislado actual apaga el proveedor. Antes de habilitar una prueba real hay que delimitar la excepción a la búsqueda manual, medir llamadas y volver a apagarla.

## B04-04 · Traslados y ficha

Se añadió el destino opcional `TransferDestinationCity` al [contrato](src/TravelCompanion.Shared/Dtos/ItineraryBuilderDtos.cs), edición y agenda. La ciudad de salida, la hora y la duración existentes determinan el intervalo en la zona del viaje. [TripTransfer](src/TravelCompanion.Api/Services/TripTransfer.cs) comprueba el par de tramos y el día común. El destino explícito impide inferir llegadas por el título. Quitar el destino convierte la entrada en un evento ordinario. Un cliente que edite sin reenviar el campo lo quitaría. No hay versiones publicadas.

- La configuración, la generación, el reemplazo y la aplicación comparten los límites del traslado y usan el hotel de llegada. [Casos de la API](tests/TravelCompanion.Api.Tests/BuilderSetupEndpointTests.Transfers.cs) para mañana y tarde, horarios exactos de frontera, huecos, cambios, borrado y propuesta obsoleta. La [migración aditiva](src/TravelCompanion.Api/Data/Migrations/20261217183000_AddReservationTransferAndCreationHash.cs) preserva reservas existentes y también almacena la huella de creación.
- [Ficha](src/TravelCompanion.Mobile/ViewModels/ScheduleItemDetailViewModel.cs), editor y recursos ES/EN conservan nombres propios y distinguen lugar sin dirección. Ver `ItineraryEditorTimeTests`, `ScheduleItemDetailTests` y `ReservationTransferMigrationTests`. Recordatorios de prueba solo en vista previa. Se excluyeron los receptores de alarmas y la entrega real en los dos perfiles.

## B04-05 · Viajes en 2027

[Recorridos HTTP](tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.BetaJourneys.cs) con proceso de prueba y base en memoria, además de los recorridos Android sobre PostgreSQL. Se probaron tres duraciones con titulares diferentes. V14 se repitió con Osaka sin oferta y con catálogo completo. Se verificaron fechas únicas, revisión, franjas, cruces entre semanas, hotel de llegada, recuperación por otro cliente, selección, conflictos, límites y catálogo. El contraste de ritmos, intereses y coordenadas sintéticas controla orden y solapamientos. No acredita tiempos reales de transporte. La cuota y la ausencia de cargos externos se controlan por separado.

Se reprodujo un error 500 de concurrencia de EF al ampliar un viaje de siete a veintiún días. Se corrigió el seguimiento de días y bloques nuevos en [BuilderTripService](src/TravelCompanion.Api/Services/BuilderTripService.cs). Evidencia `baseline/reference-replace.log`, `dates-red.trx`, `dates-green.trx`, `baseline/after-replace.json` y [prueba de regresión](tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.BetaDates.cs).

### Android · Primer candidato

APK `.review` SHA-256 `499D536041F8CEF3BCDEFF93D88C3EE65775B32E7AD98DBEF3DA0913C23AD444`. Fuentes Mobile + Shared `626F1FA17F3F4AE5AD4CF7DDCCC62CF40987E52669730812995A330A483ED93D`. Capturas y lecturas independientes en `android/`. Se entró desde «Crear mi viaje», cancelando las bases gratuitas y usando Cambiar PIN en el mapa. El emulador no mostró cartografía. La acción externa de mapa abrió la app de Google Maps sin iniciar sesión. No es una prueba de Places.

| Prueba | Resultado y evidencia |
|---|---|
| V7 · 10–16 mayo | Reinstalación limpia. Sakura QA en Tokio, visita sin fijar hora, cena D3 confirmada a las 19:00, Mirador QA de Marunouchi elegido entre dos homónimos. Se probó desvincular un hotel asociado, que limpia los datos del proveedor, y corregir el nombre de una base manual, que conserva «Base Tokyo 1». `V7-before-rename.json`, `V7-correction.png`, `V7-before-plan.json`. |
| V7 · selección | Reemplazar y descartar dejó la lectura independiente idéntica en la revisión 6. Se generó otra propuesta de siete días, se aceptó una sola idea y se recuperaron los tres originales más Marunouchi Ramen QA 10 una vez en la revisión 7. `V7-discarded.json`, `V7-selected.png`, `V7-final.json`, `V7-after-apply.png`. La ficha de la visita mostró «EVENTO» y «Dirección no disponible» en español. |
| V14 · 1–14 junio | Reinstalación limpia. Sakura QA D1–5, Kamo QA D5–10 y Namba QA D10–14. Alta de los dos trenes en pantalla, Tokio → Kioto 09:00–11:15 y Kioto → Osaka 15:00–15:45. Edición a 11:10 y restauración a 11:15. D5 y D10 mostraron las bases de llegada. `V14-setup.json`, `V14-trains.json`, `V14-edit.json`, `V14-D5.png` y `V14-10-after.png`. |
| V14 · ventanas | Reemplazo de idea, 29 elementos incluidos los dos trenes tras la primera semana y 56 tras la segunda. La proyección de D1–7 permaneció idéntica. D10 mostró Kioto a las 10:30 y 13:00, Osaka a las 16:00 y 19:30. `V14-w1.json`, `V14-w2.json`, `V14-D7.png`, `V14-D8.png`, `V14-7-after.png`, `V14-apply2.png`. |
| V14 · conflicto | Tras aplicar ambas semanas, cambiar Sakura por Ueno devolvió 409 pese a ser el único escritor. Se reutilizó la revisión de bases de la caché. Reintentar repitió el PUT sin GET. `V14-changed.png`, `V14-409.txt`. La API protegió los datos. |


### Corrección y nueva verificación de V14

[El editor](src/TravelCompanion.Mobile/ViewModels/BuilderSetupViewModel.cs) vuelve a pedir la configuración al entrar en un viaje existente. [El almacén](src/TravelCompanion.Mobile/Services/BuilderTripStore.cs) admite leer la copia sin conexión. Tras un conflicto se exige una lectura del servidor. Si las bases siguen iguales se conserva el borrador y se pide revisar antes de reenviar. Si cambian las fechas o bases, se ofrece conservar el borrador o recargar. El contexto del titular y viaje se vuelve a comprobar al regresar del servidor.

Se usó el APK corregido `947A16E3C257487F35CF200EB4A96721A094FE286B1E98E76F9AD4159BAC7502`. Se reinstaló, se abrió V14 en la revisión 7 y se cambió una base en otra sesión mientras se editaba. El 409 disparó GET. «Conservar cambios» mantuvo Ueno QA en el editor sin pisar el servidor. «Recargar viaje» recuperó la otra base, revisión 8. Se guardó Ueno en la 9. Otro cambio externo a la 10 antes de abrir la edición apareció de inmediato. Se restauró Sakura QA en la 11 al primer guardado. La comparación de los 56 elementos con la revisión 7 dio igualdad en los campos registrados. Ver `V14-true-conflict.png`, `V14-keep.png`, `V14-accept-reload.png`, `V14-avoid-stale.png`, `V14-resolved.txt` y `V14-final.json`. Se sumaron seis [regresiones](tests/TravelCompanion.Mobile.Tests/BuilderSetupViewModelTests.cs), incluida edición tras las dos ventanas en frío y caliente.


### V21 · 1–21 de julio en el APK corregido

Instalación limpia y configuración íntegra en pantalla desde Free. [Las bases](artifacts/beta04/android/V21-setup.json) y los trenes se leyeron desde otra sesión. Zona Asia/Tokyo. D1–8 Sakura QA, D8–15 Kamo QA, D15–18 Namba QA y D18–21 Ueno QA. Trenes D8 Tokio → Kioto 09:00–11:15, D15 Kioto → Osaka 15:00–15:45 y D18 Osaka → Tokio 09:00–11:30. Los hoteles asociados se eligieron de YUKU.

| Operación | Revisión | Elementos | Control |
|---|---:|---:|---|
| Antes del corte y tras el intento sin API | 4 | 3 | Mismos datos, error de conectividad y título y fecha conservados. |
| Reconectar y pulsar dos veces | 5 | 4 | Un solo POST y una cena a las 19:00 del D20. |
| D1–7 | 6 | 28 | 28 ideas propuestas, 24 añadidas. |
| D8–14 | 7 | 52 | 27 propuestas, 24 añadidas. En D8 se ve el hueco de la mañana y Kioto para después de llegar. |
| D15–21 | 8 | 74 | 26 propuestas, 22 añadidas. |
| Mover la cena al D21 | 9 | 74 | Un solo cambio de fecha. Permanecen los demás elementos, incluidas las semanas anteriores. |
| Reinstalar en inglés y reabrir | 9 | 74 | Proyección de la segunda sesión idéntica. D8 conserva el tren y la ficha muestra el par de ciudades y ambas horas. |

Se desmarcó el primer día de cada ventana y se cerró el proceso entre ventanas, entrando por PIN. Las cantidades describen esta ejecución. Se compararon título, fecha, inicio y ciudad para cada elemento previo y se cotejaron los IDs en las pruebas HTTP. Ver `android/V21-{before-cut,on-cut,after-cut,w1,w8,w15,move-after,final}.json`, `V21-counts.txt`, `V21-window{1,8,15}.png`, `V21-write-offline.png`, `V21-retained.png` y `V21-en-8-detail.png`.

### Descarga y consulta sin red

Se redirigió temporalmente el puerto del AVD a un socket de prueba local sin respuesta. Se comprobó una conexión activa antes de retirar el túnel y reconectar el transporte ADB para cortar también las conexiones persistentes. Se vio «Descarga incompleta». Tras restaurar el túnel y reintentar, «Listo sin conexión». Se retiró de nuevo, se reanudó la app y se recorrieron las tres semanas. La tira mostró Sakura en D7, Kamo en D8 y D14, Namba en D15 y Ueno en D18, D20 y D21. Se leyeron los tres trenes y sus intervalos sin respuestas de la API. Cero solicitudes recibidas durante la consulta. La app muestra además un aviso de que no pudo actualizar. Puede resultar confuso junto a «Listo sin conexión». La copia siguió siendo legible.

Evidencia `android/V21-interruption.txt`, `V21-download-pending.png`, `V21-ready.png`, `V21-offline-log.txt`, `V21-offline-D{7,8,14,15,18,20,21}.png`, `V21-offline-transfer.png`. El corte durante la escritura es distinto de perder el acuse de una escritura ya confirmada.

### Idioma y ubicación en el candidato corregido

- Android EN al 100 % tras reinstalar, D8 con «EVENT», «Transfer from Tokyo to Kyoto», «Address not available» y «Tren Kyoto» intacto. Ficha con dirección en `V21-en-address.png`. EN y ES al 150 % en `V7-loc-detail150.png` y `V7-es-detail-real.png`. En español se conservó la tilde de «Dirección». La acción Documentos se parte en dos renglones al 150 %. No se certifica toda la matriz de tamaños, teclados y pantalla física.
- Se alternó V21 → V7. La primera lectura de V7 coincidió con la revisión 7. Edición al 150 % en inglés a «Sakura QA II», revisión 8, cuatro elementos y la misma dirección manual. Ver `V7-new.json`, `V7-edit150.png`, `V7-renamed-final.json`, `V7-editor-150.png` y `V7-proposal150.png`.
- En la referencia se observaron dos solicitudes automáticas. Con el cambio se observaron cero en agenda, mapa, pestañas, planificación, reanudación y reinicio tras denegar. Se provocaron dos desde «Mi ubicación actual» al calcular una salida. Se vio una explicación antes de la segunda y la opción voluntaria de ajustes tras denegar de nuevo. Con permiso concedido y servicio apagado ofreció otro origen. Con una posición simulada se recibió HTTP 200 y se explicó que la cena no tenía ubicación verificada. Se revocó el permiso y se volvió a la agenda sin diálogo. Evidencia `android/V7-loc-*.png`, `location-granted.txt` y `location-revoked.txt`. Los conteos de permisos de plataforma se comprueban además con dobles. No se usaron biometría, TalkBack ni un teléfono personal. El lector de pantalla quedó sin ejecutar.

## B04-06 · Integridad, aislamiento y rendimiento

- [Integridad y concurrencia](tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.BetaIntegrity.cs). En PostgreSQL se descartó la respuesta de creación y aplicación ya confirmadas, se creó un cliente nuevo y se repitió la clave. Una fila por reserva, mismo ID y revisión, sin segundo consumo. Dos POST de alta manual sincronizados antes del controlador también devolvieron una sola reserva y una revisión. [La huella compartida](src/TravelCompanion.Shared/ItineraryCreationIdentity.cs) distingue reintento de reutilización con contenido distinto, que devuelve 409. Se mantuvo separada la importación de calendario.
- Cancelación antes de emitir, modificación de tren mientras se genera una propuesta desde otro cliente, rechazo de aplicación obsoleta, recarga y regeneración. La confirmación comprueba el estado original de la propuesta aunque se sustituya la revisión solicitada. Se validaron acceso caducado, revocado, lectura y cambio de titular. Las respuestas móviles tardías se descartan por contexto, incluidas las de sesión vencida.
- En `android/cycles.txt` cinco entradas Free → Cambiar PIN con doble toque, alternando V7 y V14, en el mismo proceso del primer candidato. Se usó Atrás en la segunda y se cortó la API al salir de Free en la tercera. La primera pulsación de la quinta entrada cayó fuera del botón desplazado. Se buscó su posición efectiva y se completó el ciclo. Se verificó el contenido propio de cada sesión. La denegación de acceso en todas sus modalidades se ensayó en lógica y API.


### MED-01 y MED-02 · Comparación local

Mismo AVD y equipo, APK Release, catálogo de referencia de 123 entradas, viajes con bases cargadas y sin actividades, cinco repeticiones por operación. Reloj de pared desde la orden hasta detectar la etiqueta utilizable con UIAutomator. Incluye ADB, esperas, desbloqueo por PIN tras detener el proceso en frío y lectura del árbol Android. La generación semanal es D1–7 y se descarta cada vez. La descarga manual comprueba estado y bootstrap hasta «Listo sin conexión», incluida revalidación cuando hay caché. Reanudar vuelve del segundo plano sin túnel. Las columnas finales suman solicitudes de la API local y bytes recibidos en loopback del emulador para las cinco pasadas. Pueden incluir actividad auxiliar. Estos tiempos describen el procedimiento completo. No estiman la latencia aislada de la app ni de HTTPS.

| Viaje | Ronda | Operación | Cinco tiempos en ms | Mediana | Máx. | HTTP | Bytes |
|---|---|---|---|---:|---:|---:|---:|
| V7 | 03 | Frío | 15209/17126/17492/17357/17059 | 17126 | 17492 | 25 | 86131 |
| V7 | 03 | D2 | 2338/2242/2277/2178/2202 | 2242 | 2338 | 1 | 1171 |
| V7 | 03 | D1 | 2416/2332/2257/2397/2189 | 2332 | 2416 | 0 | 0 |
| V7 | 03 | Propuesta | 3178/2479/2584/2602/2454 | 2584 | 3178 | 5 | 27705 |
| V7 | 03 | Descarga | 3040/2780/2763/2643/2662 | 2763 | 3040 | 10 | 66669 |
| V7 | 03 | Reanudar | 2394/2339/2331/2410/2382 | 2382 | 2410 | 0 | 0 |
| V7 | 04b | Frío | 16674/17072/15883/15673/16801 | 16674 | 17072 | 25 | 86238 |
| V7 | 04b | D2 | 2345/2184/2178/2179/2307 | 2184 | 2345 | 1 | 1172 |
| V7 | 04b | D1 | 2319/2177/2187/2254/2198 | 2198 | 2319 | 0 | 0 |
| V7 | 04b | Propuesta | 3252/2438/2452/2492/2518 | 2492 | 3252 | 5 | 27661 |
| V7 | 04b | Descarga | 2979/2606/2775/2623/2583 | 2623 | 2979 | 10 | 66597 |
| V7 | 04b | Reanudar | 2436/2302/2353/2419/2337 | 2353 | 2436 | 0 | 0 |
| V21 | 03 | Frío | 18350/18800/17393/20187/19168 | 18800 | 20187 | 25 | 88502 |
| V21 | 03 | D2 | 2474/2558/2228/2310/2371 | 2371 | 2558 | 1 | 1173 |
| V21 | 03 | D1 | 2384/2362/2212/2261/2250 | 2261 | 2384 | 0 | 0 |
| V21 | 03 | Propuesta | 3214/2772/2472/2579/2595 | 2595 | 3214 | 5 | 27002 |
| V21 | 03 | Descarga | 3245/2772/2824/2843/2762 | 2824 | 3245 | 10 | 67194 |
| V21 | 03 | Reanudar | 2497/2591/2724/2438/2531 | 2531 | 2724 | 0 | 0 |
| V21 | 04b | Frío | 15878/16548/19884/15496/15579 | 15878 | 19884 | 25 | 87354 |
| V21 | 04b | D2 | 2354/2180/2265/2407/2462 | 2354 | 2462 | 1 | 1173 |
| V21 | 04b | D1 | 2314/2186/2197/2196/2254 | 2197 | 2314 | 0 | 0 |
| V21 | 04b | Propuesta | 2761/2474/2474/2511/2480 | 2480 | 2761 | 5 | 27382 |
| V21 | 04b | Descarga | 3139/2635/2720/2726/2609 | 2720 | 3139 | 10 | 66882 |
| V21 | 04b | Reanudar | 2308/2330/2356/2310/2350 | 2330 | 2356 | 0 | 0 |

Fuente `comparison.csv`, originales `{baseline,measured}/med-{7,21}.csv`. En 03 una selección prematura de un día se descartó y se repitió la ventana correcta. Diez cambios D1 ↔ D2 en caliente, PSS en KiB de `dumpsys meminfo` antes → después. V7 03 226532 → 248405 y 04b 218484 → 241624. V21 03 225646 → 249268 y 04b 217870 → 241993. Ninguna mediana comparable empeoró más del 20 %. Se vio crecimiento de memoria durante el calentamiento en ambas rondas. PSS por sí solo no mide retención de páginas. Faltan perfiles de objetos en ciclos largos y la medición HTTPS sobre el dispositivo final.

Se repitieron todas las muestras tras corregir V14. El APK 04b se mantuvo instalado con huella verificada y se borraron los datos del paquete antes de medir. En arranque se vieron lecturas transitorias sin nodo raíz de UIAutomator. El reloj siguió corriendo hasta la aparición de la agenda. Ninguna de las cinco muestras por operación se sustituyó por un tiempo de servicio.

## B04-07 · Revisión y artefactos

### Ejecución reproducible

SDK .NET 10.0.401 y PostgreSQL 17 local. Rutas relativas a la raíz del repositorio. Estos son los comandos de verificación agrupados, con las opciones comunes de Release. Las variables protegidas y los valores de acceso quedan fuera. El servidor de prueba se publicó localmente, se migró en un clúster descartable y se sirvió solo en el loopback. Las pruebas relacionales recibieron `TRAVELCOMPANION_TEST_POSTGRES` para ese clúster. La comprobación de entorno se ejecutó en InternalReview. Se usó el caché de NuGet, sin consultas de auditoría externas.

```powershell
$out = 'artifacts/beta04'
$common = @('-c','Release','--verbosity','minimal','-p:RunAnalyzers=true','-p:EnableNETAnalyzers=true',
            '-p:NuGetAudit=false',"-p:RestoreSources=$HOME/.nuget/packages")
$server = 'src/TravelCompanion.Api/TravelCompanion.Api.csproj'
$worker = 'src/TravelCompanion.Notifications.Worker/TravelCompanion.Notifications.Worker.csproj'
$mobile = 'src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj'
dotnet build $server @common --artifacts-path "$out/final"
dotnet build $worker @common --artifacts-path "$out/final"
dotnet publish $server @common --artifacts-path "$out/final" -o "$out/api"
dotnet "$out/api/TravelCompanion.Api.dll" --check-launch
foreach ($p in 'Api','Shared','Mobile') {
    dotnet test "tests/TravelCompanion.$p.Tests/TravelCompanion.$p.Tests.csproj" @common --artifacts-path "$out/final" --logger "trx;LogFileName=$p.trx" --results-directory $out
}
# En cada perfil se restauraron Mobile para Android y Shared antes del build con --no-restore.
dotnet build $mobile @common -f net10.0-android -p:TravelCompanionInternalTesting=true -p:AndroidPackageFormats=apk
dotnet build $mobile @common -f net10.0-android -p:TravelCompanionBeta=true -p:TravelCompanionBetaApiBaseUrl=https://beta.invalid -p:AndroidPackageFormats=apk
```

Android usó una carpeta temporal de compilación independiente. Se comprobaron los APK con `apksigner verify --print-certs`, `aapt dump badging`, `aapt dump xmltree` y `aapt list`. En el AVD propio se usaron `adb install --no-incremental -t`, `adb reverse tcp:5289 tcp:5289`, UIAutomator, screencap, dumpsys, lectura de bytes de loopback y logcat de fallos. Para interrumpir, `adb reverse --remove tcp:5289` y `adb reconnect`. No se distribuyeron los paquetes.

| Control | Evidencia y resultado |
|---|---|
| API | `Api.trx`, 788 aprobadas, cero fallos, una omisión. 67 resultados aprobados con Postgres en el nombre. La exportación privada opcional de noviembre no se suministró. |
| Mobile | `Mobile.trx`, 1.040 aprobadas, cero fallos. En una pasada intermedia faltaba el indexador del doble de localización de LogoutHarness. Se actualizó el doble y se volvió a ejecutar la suite. |
| Shared | `Shared.trx`, 122 aprobadas, cero fallos. Total vigente **1.950 aprobadas y una omitida**. Las pruebas focalizadas no se suman otra vez. |
| API y Worker | Compilaciones sin errores ni avisos. DLL local de API SHA-256 `5641A5B73C756811E38607AE20748EF34CBC03B7AEE0596736A7C0A20338BD1C`. Worker compilado sin ejecutar entregas. |
| Datos | `ReservationTransferMigrationTests` coteja modelo, SQL idempotente y columnas anulables. Prueba incremental en PostgreSQL con reservas existentes. No se aplicaron migraciones remotas. |
| Android | `review-build.log` y `beta-build.log`. Cero errores y 210 advertencias XC0025 de bindings por perfil. Optimización de tamaño y AOT en Release. 212 entradas libaot por paquete, sin receptores de alarmas de reservas en los manifiestos. |
| APK local | `com.yuku.travelcompanion.review` 1.0 (155), SHA-256 `947A16E3C257487F35CF200EB4A96721A094FE286B1E98E76F9AD4159BAC7502`. Se cotejó el instalado con `sha256sum`, ver `measured/installed.txt`. |
| APK de ensayo | `com.yuku.travelcompanion.beta` 1.0 (155), SHA-256 `C1345C2FE9D984F47062AF3A548C758E8EADA64611275C4B4C393BFDF58BDF7E`. URL de compilación `https://beta.invalid` comprobada en metadatos. Sin instalación ni conexión remota. |
| Firma | `packages-review.txt` y `packages-beta.txt`. Certificado local SHA-256 `D69A6CF0FCD1A96867F619C3222B2D1E936DB07637C275C306A0DE1E88F50CF2`. No acredita autorización de Maps ni firma de distribución. |

### Identidad del código probado

Sin commit nuevo, se usa SHA-256 de manifiestos ordenados de archivos de Git, incluidos los nuevos no ignorados. La base está al comienzo de este informe. Las rutas de captura incluyen las entradas de compilación comunes. El control es específico de los proyectos que cambian.

| Contenido | Entradas | SHA-256 |
|---|---:|---|
| src, tests y archivos de compilación al último pase móvil | 947 | `0CE7595EF12E2A5F7BC2A267F1745E899DAC8170A3605CE86C019DB5BCFC8034` |
| API y Shared | 386 | `E2511460B20E7267126A821C7D0641E78C0B189C7DB2A4FE5773449E7F00F773` |
| Mobile y Shared, ambos APK finales | 381 | `B051DA261C8E7405047DE62ECE789DE3793FD19BFDDDD551131C5E34BE969F59` |

La última ejecución de API se hizo en `all-test3.sha256`. La diferencia hasta `all-test4.sha256` corresponde únicamente al cliente y sus pruebas tras el 409. API, Worker y Shared conservan sus entradas. El APK de referencia 03 tiene SHA-256 `9A80E79799123DCEA288A1DD2CD2FFB6DA4E6CF357D30C0A1616A56F8213C592`. La medición intermedia de 04a queda en `candidate/` y las compilaciones sustituidas en `v1/`.

### Preparación de la beta HTTPS

- [Perfil de Android](src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj) y [origen compartido](src/TravelCompanion.Shared/BetaApiOrigin.cs). Un solo origen HTTPS sin rutas ni credenciales, sin sustitución en ejecución ni descargas externas. Se rechazaron URL ausente, localhost y mezcla de perfiles en `beta-rejections.log`. El paquete local sigue limitado al loopback.
- [API InternalBeta](src/TravelCompanion.Api/Services/RemoteBeta.cs). `BetaTesting__ApiOrigin` debe coincidir con el host asignado. Nombre `BetaTesting__DatabaseName` con prefijo `tc_beta_` coincidente con la conexión TLS, clave de marcadores exclusiva y cuatro PIN sintéticos de `BetaTesting__Pins` únicamente en la migración explícita. No ejecutar el Worker con estos perfiles. Los controles de host y configuración no acreditan el aislamiento físico de una instancia remota.
- `check-launch.json` confirma en el perfil local compras, correo, OpenAI, Google Places y Google Routes apagados. [Pruebas de aislamiento HTTPS](tests/TravelCompanion.Api.Tests/RemoteBetaTests.cs) verifican el rechazo efectivo de host o protocolo incorrecto, compras, restauración, canje, callback comercial, verificación, correo y registro de dispositivos. Se usó el servidor de pruebas. No se contactó Render.

## B04-08 · Condiciones para levantar la retención

| IDs | Qué falta y quién puede resolverlo | Repetición exigida |
|---|---|---|
| MAP-01, MAP-02, UX-02, MED-02 | Equipo móvil y administrador de Maps. Facilitar Android físico y autorización del SDK para el paquete y certificado definitivos. | FM-01 a FM-04, ES/EN, 100/150 %, tecla Atrás, cinco cambios de PIN, teclado, controles de 48 dp, texto largo y estabilidad prolongada. La prueba de fondo sin teselas no cierra el mapa. |
| REL-01, REL-02 | Responsable de infraestructura y firma. Proveer origen de prueba acordado, base exclusiva con TLS, claves separadas y mecanismo de firma. | Recompilar con el origen real y confirmar AOT, recorte, firma y tráfico efectivo desde el APK final. Repetir las suites afectadas si se modifica el código. |
| REL-03 | Responsable del repositorio y CI. Sin autorización para publicar esta revisión local y sin manifiesto de Azure Pipelines para ella. | Ver [pipeline](https://github.com/JuanBZ92/TravelCompanion/blob/0573ff74b88407214ebe8f14d67c2f2ccc1e9665/azure-pipelines.yml) completo, Build, RelationalAndMobile, TerraformValidate y ReleaseCandidate. Exigir `validated-release` del mismo SHA. La comprobación de GitHub sobre la base no mostró ejecuciones y no sustituye a Azure. |
| REL-04, FIN-01 | Responsable de la beta. Falta autorización específica de Render. | Registrar versión previa, respaldo y procedimiento de retorno. Aplicar solo la migración de beta, validar SHA servido, HTTP 200 en salud y disponibilidad con `database=ok`, PIN, lectura y escritura fuera de ADB. Repetir V7, V14 y V21 desde cero con el mismo APK, incluidas las restricciones de sesión y las mediciones. Detener ante fallo. |
| FIN-02 | Producto y una persona ajena al desarrollo. | Supervisar V7 sin guiar la navegación. Registrar instalación, Free, PIN, fechas, hotel, visita, idea y recuperación sin conexión. Corregir y repetir cualquier paso que requiera ayuda. |
| BUS-04 | Responsable del proveedor y del gasto. Solo condiciona la modalidad con búsqueda externa. | Sin credencial y techo aprobados sigue apagado. Tras autorización, comprobar coincidencia local con cero solicitudes, búsqueda externa sin coincidencia local, detalle elegido, recuperación y apagado. |

### Para después

Mantener fuera de esta entrega las ventas y renovaciones reales, avisos efectivos, iOS, optimización de rutas por proveedor y ventanas de más de siete días en una operación. Anotar para diseño el salto de línea de Documentos al 150 % y la convivencia del aviso de conexión con la indicación de copia lista. Revisar XC0025 por pantalla con mediciones antes de cambiar la compilación de bindings globalmente.


## Cierre local

- El APK corregido repitió los cinco cambios de PIN con el mismo proceso, con doble toque, Atrás en el segundo y salida sin túnel en el tercero. Se alternaron V7 y V21. Se comprobó el día de inicio propio de cada sesión en `measured/cycles.txt`. No se observaron cierres, ANR ni bucles. En `measured/process-objects.txt` se registraron una actividad, 19 contextos y 2, 2, 3, 3 y 4 raíces de vista en los cinco ciclos. PSS en KiB de 316452, 315460, 326321, 323544 y 339076. Tras una espera corta había cuatro raíces y 338014 KiB. MED-02 sigue parcial. El próximo control es identificar las instancias que sobreviven al cierre de sesión en un perfil de memoria. No se puede afirmar que sean páginas filtradas a partir de estos contadores.
- Se cotejaron los manifiestos de entrada y salida de ambos APK y del servidor con los archivos finales, las huellas consignadas y los 36 IDs en orden. `git diff --check` y `git diff --cached --check` sin errores. HEAD y el índice previo se conservaron. Se modificaron 68 archivos de producto y pruebas existentes y se agregaron 18 fuentes de producto y pruebas, además de estos dos informes. No se hizo commit, push, deploy ni distribución.
- `before.txt` y `restored.txt` coinciden tras restaurar escala, idioma y desinstalar el APK. El servicio de ubicación del emulador volvió a su estado inicial. Se retiró el túnel, se detuvieron los clústeres PostgreSQL y la API y se verificó el puerto 5289 libre. Se eliminó el AVD propio y se retiraron los archivos de acceso temporales. La revisión automática rechazó por política el borrado recursivo de las cinco carpetas de PostgreSQL, claves locales y logs del laboratorio. Quedaron detenidas y fuera del repositorio en `%TEMP%\travel-review-*`, aproximadamente 789 MiB en total. No compartir esos directorios. Los directorios de esta ejecución se identifican por sus sufijos iniciales `95425952`, `11a90cd1`, `a33363b2`, `ac7c6719` y `6760622e`. Se conservan las evidencias locales bajo `artifacts/beta04/`.
