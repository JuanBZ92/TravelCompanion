# M11-00 · Validación de la beta MAUI 10 en el Samsung

19 de diciembre de 2026 · [Plan y criterios](maui-net11.md) · [Matriz de beta interna](../../PLAN_MEJORAS_04.md)

**Validación parcial.** El Samsung quedó con el 168 de MAUI 10. En ese teléfono pasaron la escritura con reingreso, 16 toques en Free y cinco salidas. Se conservaron los datos de V7, V14 y V21. En dos emuladores limpios el 168 abrió Tokio a escala mundial. El candidato 169 corrigió ese encuadre en dos emuladores nuevos y la división de la etiqueta de documentos en ambos idiomas. Falta validar el 169 en el Samsung. Quedan las altas remotas independientes de A03, partes de S06 y S08, la sesión con otra persona y la aprobación final. No se inició la migración ni se cambió el backend.

## R12 · Encuadre de Android y rótulo de la ficha

| ID | Control | Flujo y criterio | Estado |
|---|---|---|---|
| R12-01 | MAP-01, S01 | En Free de Android, esperar a que el mapa nativo admita el encuadre y tenga dimensiones. Probar ambos órdenes de llegada, primera instalación y Tokio sin intervención en AVD nuevo. | Pasa en 2/2 AVD nuevos. Lógica de espera comprobada. No se instrumentó el orden de los avisos de Android. |
| R12-02 | MAP-02, S02 | Aplicar la última ciudad o selección vigente sin volver a centrar tras zoom, cierre o reanudación. No usar la cámara de otra vista. Cambiar a Kioto y volver. | Pasan cambio, selección, cierre, zoom y reanudación. Sin recreación forzada del controlador nativo. |
| R12-03 | UX-02, S08 | Sustituir solo el rótulo de vinculación en la ficha por Archivo / File. Preservar el nombre accesible completo, iconos, acceso y tamaño. Verificar los recursos y comprobar texto a 100 y 150 % en ambos idiomas. | Pasan recursos y cuatro variantes en AVD. Pendiente en Samsung. |
| R12-04 | A05 | Conservar 168 y comprobar fuentes, regresión, compilación, origen y firma del candidato de MAUI 10. Distinguir emulador y Samsung. | Pasan la reconstrucción, la compilación, las pruebas y la firma. Falta la validación física de 169. |

### R12 · Cambios y regresión local

En [MapZoomControls](../../src/TravelCompanion.Mobile/Platforms/Android/MapZoomControls.cs) se comprueban la instancia de Google Maps y el ancho y alto de su vista. Si falta la medida se espera al cambio de disposición. Se suelta el evento al obtener dimensiones válidas o cambiar el controlador. [FreeMapPage](../../src/TravelCompanion.Mobile/Pages/FreeMapPage.xaml.cs) no da por presentados la ciudad ni el marcador mientras falte la cámara o la cabecera necesaria. Tras el aviso usa la vista previa y la selección actuales. La cámara no se vuelve a ajustar por cada cambio de tamaño. No se aplican demoras fijas.

En la [ficha de actividad](../../src/TravelCompanion.Mobile/Pages/ScheduleItemDetailPage.xaml#L155) se cambió solo el rótulo de la acción de vinculación a Archivo / File. La descripción completa del botón y los permisos siguen siendo los mismos. Entre el manifiesto móvil de R8d y el nuevo cambiaron seis archivos, los cuatro anteriores y los dos recursos. En pruebas cambiaron [FreeMapViewModelTests](../../tests/TravelCompanion.Mobile.Tests/FreeMapViewModelTests.cs) y [ScheduleItemDetailTests](../../tests/TravelCompanion.Mobile.Tests/ScheduleItemDetailTests.cs) sobre R9.

En Release con caché local, `dotnet test` con `--filter "FullyQualifiedName~FreeMap|FullyQualifiedName~ScheduleItemDetailTests|FullyQualifiedName~BetaTextPreview"` pasó 52/52. La suite completa móvil pasó 1138/1138 y Shared 122/122, sin omisiones. Los TRX móvil y enfocado contienen, en ambos, los siete casos de cámara y los dos de localización. El control de lógica no prueba el orden de los avisos reales de Android. Se separa la comprobación nativa.

### R12-04 · Paquete Android de beta

Se repitieron la restauración y la compilación Android de R8d para el perfil HTTPS con `ApplicationVersion=169` en salidas nuevas. `dotnet build` en Release para net10.0-android, sin restauración implícita, sin compilación incremental y con AOT secuencial. Cero errores y 210 advertencias XC0025. Firma v1/v2/v3 con el mismo certificado de 168 y 41.725.487 bytes. Paquete `com.yuku.travelcompanion.beta`, sin tráfico en claro. Se comprobaron origen HTTPS exclusivo de beta, los dos cambios de R12 y 106 bibliotecas AOT por arquitectura. Huella SHA-256 de la DLL en arm64-v8a y x86_64 `5F40310A2119655B60D9A47331CE86E9E238DAF2C0DD7D03FBA26E04DEA43B11`.

Base `2d0ac8c4df33531e53d72be65dd4b6c4c177beb6` con los tres parches completos de R12. Sin sumar parches anteriores. Se comprobaron los 28 archivos de los parches, los finales de línea y la reconstrucción de 385/385 insumos de aplicación y 120/120 de pruebas y auxiliares. Los manifiestos coinciden antes y después de compilar y ejecutar las pruebas.

| Archivo local en `artifacts/beta06/physical/m11-00/r12` | SHA-256 |
|---|---|
| `candidate-after.sha256` | `00C62F8A8D54620FA0B5E28A56E95119EA91BBE84C42212555CB646414A55D48` |
| `eol-169.json` | `642DDCC4C2D6128CD653151DBAC4D920F5B1B3D6E8A19C492FB75948D1900FEF` |
| `focused.trx` | `F711CE1CB638B7A5DBBE733249F8E3FFD561AACCB1BC7111B30B42D357207060` |
| `mobile-169.patch` | `A4652EB3F0CDF88F7AA3944C766A8174AA333022D3B6C6802BAD5EA7E6327B5E` |
| `mobile-final.trx` | `B2BCFF71BA582E46A493557E75F617382B7E4ACA8027D01FB419DA3B50C9B0CD` |
| `new-map-169.patch` | `4CDFE80956E2E3BB2490D15E4EB6BA3D02EE831E88DFA97B37E71D26379E71ED` |
| `new-test-169.patch` | `3F51C54D3C776C1C5B64FD41051DB6BD14842E3AD612239C4D80CEAED1038573` |
| `shared-final.trx` | `E5173E6D34F746E935BE66E79C9F70523D6F0B792E045AD1E8E4E5A18B34F6C5` |
| `tests-after.sha256` | `A722343159AA513C691ABA6141D24A230111D2481C91D70BCEC08034A54029EB` |
| `TravelCompanion-beta-169.apk` | `38D643FA5CB45E9C35CA81EB599946EEA9F6705B41D94126E2EEB43859667144` |

### R12-04 · Cotejo de dependencias y casos de prueba

Para el 169, SDK .NET 10.0.401, Android .NET SDK 36.1.69, Build Tools 36.0.0, OpenJDK 21.0.8 y ADB 36.0.0. Se contrastaron `dotnet --version`, las propiedades de MSBuild de Release, `project.assets.json` conservado tras la limpieza y el paquete firmado. La propiedad general `MauiVersion` se evalúa a 10.0.20. Las referencias explícitas del [proyecto móvil](../../src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj#L142) y el grafo restaurado confirman Microsoft.Maui.Controls, Microsoft.Maui.Controls.Maps y Microsoft.Maui.Maps 10.0.60, con Xamarin.GooglePlayServices.Maps 119.2.0.3. El manifiesto de Android declara API mínima 23, destino 36 y compilación 36. Se volvió a comprobar la identidad de firma entre 168 y 169.

Se compararon por nombre y versión las tres listas restauradas de `net10.0-android`, `android-arm64` y `android-x64` con R7. Cada una contiene las mismas 136 entradas, 135 paquetes y el proyecto Shared. Lista preservada en `r12/resolved-packages.txt`, SHA-256 `1A1993974DCD9B3F8A87D760A391FD94B100BD70F03790D9840E9952B0B0A243`. Es un cotejo de versiones, no de la identidad binaria de cada paquete.

En `mobile-final.trx` de R12 se verificaron 1138 resultados con nombre único y estado Passed. Están los 1131 nombres de R9, incluidos los 12 casos de respuesta tardía, los 1049 de R4 y los 52 del filtro de R12. Los siete adicionales respecto de R9 son las variantes de espera de la cámara. No se suman los subconjuntos. El cotejo por nombre acredita su ejecución y conserva los límites de cada prueba. No prueba la entrega tardía en pantalla ni sustituye las altas independientes. `git diff --exit-code` contra la revisión de la API de beta confirmó que no hay diferencias en las fuentes de API y Shared. Los controles S07 de PostgreSQL siguen siendo los del laboratorio documentado, sin nueva inyección de fallos.

### R12-01 y R12-02 · Android 16, primer emulador nuevo

Se usaron AVD descartables con la misma imagen, perfil y configuración que R11. Se verificaron salud, disponibilidad, SHA de la API y las revisiones remotas antes de la serie. Primera instalación de `com.yuku.travelcompanion.beta` 169 sin túneles, SHA-256 instalado verificado. Desde el acceso se seleccionó EN al 150 %, Crear mi viaje y Cancelar. Sin cambiar de ciudad, se vieron primero los dos grupos de marcadores y luego la cartografía de Tokio en `first-f1`, `first-f2` y `first-f3`. En R11 el mapamundi seguía visible en este punto y no se recuperó hasta cambiar de ciudad.

El primer recorrido se interrumpió a las 22:26:07 CET. El registro del mismo proceso mostró otra vez la actualización de `googlecertificates` e inmediatamente SIGKILL. Tras volver a abrir, la sesión Free mostró un aviso de ciudades no disponibles. Reintentar recuperó Tokio con 2 gratis y 64 con pase (`restart`, `retry`). La evidencia no permite atribuir el aviso al módulo ni al servicio. Se mantuvo separado del control del primer encuadre.

En inglés al 100 % se cambió a Kioto y se volvió a Tokio. Un toque directo abrió Ueno 35/66. Atrás cerró la ficha y preservó la zona. Se amplió el mapa y se pasó por Inicio. El rectángulo de la captura con origen (0, 480) y tamaño 1080 × 990 cambió al ampliar. Al reanudar, el SHA-256 del recorte PNG fue idéntico al de la captura ampliada (`D8648DB68BD65B47158EF56CB0016D491996FC97E469BFC6F0D84C3ACF6121B8`). Ver `en100-k`, `en100-t`, `en100-pin`, `en100-closed`, `en100-zoom` y `en100-back`. Esto prueba la reanudación corriente, sin forzar la sustitución del controlador nativo del mapa.

### R12-03 · Ficha de V14, D1

Se entró por PIN en EN 100 %, ES 100 %, ES 150 % y EN 150 %. Cada vez se confirmó la base Sakura QA, Planificar, la actividad de Marunouchi, la vuelta a la agenda y el cierre. La tercera etiqueta mostró Archivo o File en una sola línea en las cuatro capturas. Con texto ampliado ocupó 223 × 65 px, frente a los 223 × 130 px de R11. Se conservaron los cuatro iconos, las áreas de 137, 137, 137 y 126 px por lado y las descripciones completas, incluida «Vincular o cambiar documento» o «Link or change document». Ver prefijos `en100`, `es100`, `es150` y `en150` con sufijos `agenda`, `detail`, `end` y `logout` en `r12/physical`. En esos cuatro accesos no reapareció la carga incompleta de R10. Se mantiene abierta su causa.

### R12 · Segunda instalación limpia y cierre

Se creó otra vez el AVD, se confirmó la ausencia de YUKU y de túneles y se instaló el mismo 169 con huella verificada. Se usaron el mismo perfil y la secuencia EN al 150 % de R11. Se observó el fondo en carga y luego Tokio con los dos grupos de marcadores sin cambiar de ciudad. El encuadre se mantuvo de 22:32:07 a 22:32:42 CET (`second-f2` a `second-f7`). Resultado de primera apertura con el mismo procedimiento en emuladores nuevos, **168 falló 2/2 y 169 pasó 2/2**. No se midió el orden exacto de los avisos nativos ni se infirió una tasa general de fallos.

Toques directos en Tokio, Ueno 35/66 y candado 64/66. En Kioto, Kawaramachi 12/65 y candado 27/65. El símbolo se mantuvo en la selección y la ficha con pase ocultó el lugar. Osaka mostró 0 gratis y 65 con pase. Se recuperó Tokio al volver. Ver `second-free`, `second-locked`, `second-kfree`, `second-klocked`, `second-o` y `second-return`. Este muestreo en inglés ampliado no sustituye la matriz de cuatro combinaciones en el Samsung.

A las 22:33:44 CET se interrumpió el cambio de sesión en el emulador. Se volvió a comprobar el mensaje de actualización de `googlecertificates` y la señal 9 para ese proceso. Se volvió a abrir desde el acceso, se repitió Free → Cambiar PIN → V14 en EN al 150 %, se comprobaron D1 y File sin corte, y se cerró la sesión (`second-restart`, `second-reenter`, `second-agenda`, `second-end`, `second-logout`). Ambos AVD de R12 se retiraron con cero túneles. La API y las huellas remotas coincidieron con R10-07, incluidas las revisiones 16, 12 y 15 y los tres cierres 204 con relectura 401.

El inventario local `r12/physical/series-169.sha256` incluye 55 capturas y tiene SHA-256 `28C21AD77E8F4C4F651ACD387BD1393DE96532896B561B55074B83D14DB29B18`. La revisión automática rechazó por política el borrado recursivo del directorio temporal creado en D. Se ejecutó `dotnet clean` con las salidas independientes de Mobile, Mobile.Tests y Shared.Tests, los tres con código 0. Quedaron 130,1 MiB en `D:\Yuku-M11-R11`. El expediente y los APK se conservan aparte. No se tocó el Samsung en R11 ni R12.

## R11 · Reproducción de S08 en Android aislado

| ID | Control | Recorrido y evidencia de aceptación | Estado |
|---|---|---|---|
| R11-01 | A05, S08 | Verificar versión, origen y huella del 168 HTTPS. AVD separado del Samsung y sin túnel. Cotejar salud, catálogo y estado de los viajes. | Pasa. Instalación limpia del mismo paquete y SHA-256 de R10. Origen y revisiones confirmados. |
| R11-02 | S06, S08 | Con instalación local nueva, entrar a Free en EN al 150 % y pasar a V14. Registrar si se ven base, actividad y Planificar al primer intento, la recuperación y los cambios de contexto. | V14 abrió D1 completo sin reintento. Incidencia de encuadre del mapa en el primer arranque de Free. |
| R11-03 | S08 | Comprobar la ficha de actividad, barra de acciones, imágenes, textos y dimensiones en las combinaciones disponibles. Distinguir salto de línea, recorte, superposición y área pulsable. | Parcial. Imágenes, dimensiones y descripciones correctas en los cuatro controles. La etiqueta de documentos se divide en ambos idiomas al ampliar. |
| R11-04 | S06, A05 | Comprobar salida y reanudación, contrastar los datos de beta y retirar el entorno temporal. | Pasa. Cierres en el AVD, huellas remotas conservadas y ambos AVD retirados. |

### R11-01 y R11-02 · Instalación y cambio de contexto

19/12/2026, 22:05 CET. AVD temporal Yuku_R11 sin cuentas, Pixel 6, imagen Google Play local API 36 x86_64, 1080 × 2400 a 420 dpi. Solo se operó sobre ese AVD, sin cambiar ajustes globales. Se confirmó ausencia del paquete y de túneles inversos. `adb -s emulator-5638 install` del APK HTTPS de R8d y comprobación de `pm path`, versión 168 y huella instalada idéntica a R10. El servicio de beta respondió con la misma versión de R10, salud 200 y disponibilidad 200 con base disponible. Antes del ensayo se verificaron V7, V14 y V21 en revisiones 16, 12 y 15 y las mismas huellas de contenido. Las únicas altas locales fueron las de instalación. Se usaron los viajes sintéticos remotos existentes.

En EN al 150 % se pulsó Create my trip, se canceló el formulario nuevo y se abrió Free. El panel de Tokio mostró 2 gratis y 64 con pase, pero la primera cartografía se quedó a escala mundial. Dos capturas separadas por unos nueve segundos (`free-final` y `tokyo150`) lo muestran. Al pasar por Kioto y Osaka (2/63 y 0/65) y regresar a Tokio se vieron ambos grupos de marcadores. Cambiar PIN → V14 mostró en el primer intento D1 con Sakura QA, Plan your days y Marunouchi Galería QA 05. Evidencia local bajo `artifacts/beta06/physical/m11-00/r11/physical`, desde `boot` a `v14first`. La carga incompleta de V14 de R10 no quedó reproducida por este ensayo.

Al abrir por primera vez la actividad de D1 se observó también una toma del mapamundi. Se desplazó la ficha y, al volver desde Inicio, se conservó el contenido y el proceso. Dos segundos después, a las 22:09:36 CET, Android registró `DynamiteLoaderV2Impl: Module config changed, forcing restart due to module googlecertificates` e inmediatamente SIGKILL del mismo proceso. El búfer de fallos no mostró una excepción de la app. Se separó este reinicio del problema de encuadre. Al reabrir, la agenda estaba protegida. Se eligió el acceso por PIN y se recuperó D1. La vista previa del 150 % se había reiniciado al 100 %. Por eso `v14again` y las dos tomas con prefijo `resume150-` son del 100 %, como confirman las alturas de texto. Ver también `restart`, `en100-resume` y `en100-top`.

### R11-03 · Actividad de V14, D1

Se abrió la misma actividad desde la agenda en las cuatro condiciones. El día 1 mantuvo la base Sakura QA, Planificar y las actividades. Al volver del segundo plano se mantuvieron la ficha y el desplazamiento. Se comprobó la vuelta a la agenda y la salida por Cuenta en las sesiones con proceso estable. El reinicio de la primera sesión se consigna arriba.

| Idioma y escala de la app | Ficha y barra inferior | Evidencia |
|---|---|---|
| EN 100 % | Tokio con marcador. Las cuatro etiquetas ocupan una línea. | `v14again`, `resume150-detail`, `resume150-end`, `en100-resume` |
| ES 100 % | Tokio con marcador. Las cuatro etiquetas ocupan una línea. | `es100-agenda`, `es100-detail`, `es100-end`, `es100-resume` |
| EN 150 % | «Documents» se divide en dos líneas en la misma ficha. Mapa inicial pendiente de contraste. | `v14first`, `en150-detail`, `en150-end`, `en150-resume` |
| ES 150 % | «Documentos» se divide en dos líneas. Tokio conserva el marcador tras reanudar. | `es150-agenda`, `es150-detail`, `es150-end`, `es150-resume`, `es150-top` |

En el [detalle](../../src/TravelCompanion.Mobile/Pages/ScheduleItemDetailPage.xaml#L141) se ven los SVG de mapa, diario, documento y gasto. El árbol de Android expuso los botones en los idiomas correspondientes, con descripciones de la acción. Las cajas de los tres primeros miden 137 × 137 px y la del gasto, 126 × 126 px. A 420 dpi, el mínimo de 48 dp equivale a 126 px. El rótulo de la tercera columna pasó de 223 × 44 a 223 × 130 px. El texto sigue completo, sin invadir el botón contiguo. Es una división dentro de la palabra como la de R10. No se activaron vínculos externos ni se adjuntaron archivos. La comprobación de imágenes se limita a la cartografía e iconos visibles. No incluye una galería personal ni TalkBack.

Se confirmó que el acceso vuelve a aparecer tras cerrar cada sesión. Una vez fuera de V14 se restableció el idioma del paquete y se vaciaron solo los datos de la instalación descartable del AVD. Al repetir Free en inglés al 150 % con los servicios de Google ya inicializados se vieron Tokio, la cartografía y ambos grupos desde la primera captura de mapa, y se mantuvieron durante los 22 segundos entre la primera y la última (`en150b-start`, `en150b-later`, `en150b-30`). Se salió por Cambiar PIN y se retiró el primer AVD. No se utilizó el Samsung en R11.

### R11-04 · Primer uso de Maps y devolución del laboratorio

En un segundo AVD recién creado con la misma imagen, APK y escala EN al 150 %, el mapa mostró la carga inicial y luego otra vez el mapamundi. Las capturas `first2-f2` a `first2-f7` abarcan de 22:17:57 a 22:18:31 CET. Sin interacción, el panel indicaba Tokio con 2 gratis y 64 con pase, sin los grupos visibles a esa escala. Se confirmó de nuevo a las 22:18:47 (`first2-before`). Tras tocar Kioto y volver a Tokio se vieron las ubicaciones (`first2-k`, `first2-t`). Resultado de primera apertura en dos AVD nuevos, 2/2 con fallo. **MAP-01 pasa en el Samsung actualizado, pero el 168 falla el primer encuadre en estos emuladores limpios.**

El ensamblado local Microsoft.Maui.Maps 10.0.60 muestra que MapHandler.InitialUpdate puede ejecutarse al llegar el mapa y al cambiar el diseño. MoveToRegion captura el fallo al ajustar los límites de cámara y el primer intento puede quedar consumido. En 168 la página daba por presentada la ciudad en cuanto la raíz y la cabecera tenían dimensiones. Es una causa posible. No se observó la excepción directa en Android.

Al terminar se comprobaron el acceso tras cerrar, cero túneles y la eliminación de los dos AVD temporales. En la beta se repitieron los controles HTTPS de R10-07 con iguales resultados, incluidas las tres revisiones, huellas, cierre 204 y lectura 401. El inventario `r11/physical/series-168.sha256` incluye 61 capturas locales. SHA-256 `C1382894653CF673D0C698F71DC9338BBF2FADE3BD7050D0527E4CB61D2F214A`.

## R10 · Samsung, APK 168

| ID | Control | Recorrido y evidencia de aceptación | Estado |
|---|---|---|---|
| R10-01 | A01 y A05 | Actualizar 165 a 168 sin borrar datos. Comprobar firma, SHA-256 instalado, origen, servicio de beta, salud y disponibilidad. | Pasa. 168 instalado sobre 165. Salud y disponibilidad en 200 con base disponible. |
| R10-02 | S01, MAP-01 | En Free tocar directamente marcadores gratuitos y restringidos de Tokio y Kioto en ES y EN, a escala normal y ampliada. Verificar cartografía, selección y contenido de ficha. | Pasan 16/16, con mapa y ficha. |
| R10-03 | S02, MAP-02 | Osaka, prioridad, flechas, cierre, reintento y cinco salidas de Free. Incluir sin conexión, doble toque, Atrás y regreso. | Pasa en las tres ciudades disponibles. Cinco salidas sin cambio de proceso. Ciudad vacía en R8-01. |
| R10-04 | S08 | Comprobar cabecera y muestrear el área efectiva de un marcador. Revisar textos, teclado, búsqueda, fichas, desplazamiento y reanudación. | Parcial. Pasan la cabecera y las dos muestras táctiles. Documents se parte dentro de la palabra en EN al 150 %. |
| R10-05 | A01, S03 y S06 | V7 en beta. Editar y releer una cena con PIN. Cotejar revisión, identidad, permisos y restauración. Probar Cancelar en el hotel y la propuesta sin alterar el itinerario. | Pasan la edición, el reingreso, la restauración, Cancelar y el descarte de propuesta en V7 existente. |
| R10-06 | S04 y S05 | V14 y V21 existentes. Contrastar fechas, bases, cambios de semana y actividades. Probar la agenda de V21 sin API con sesión válida. | Pasan la relectura, las consultas sin red y la edición con reintento. Error recuperable al abrir V14. |
| R10-07 | S06 y A05 | Contrastar cambios de contexto y estado final de los datos. Devolver equipo, comprobar ajustes, red, permisos y cierre. | Pasan los cambios entre titulares, la reconciliación y la devolución del Samsung. S06 y A05 siguen parciales. |

### R10-01 · Identidad y reintento

19/12/2026, inicio 21:35 CET. Samsung SM-S948B, Android 17 API 37, 1440 × 3120, 600 dpi, escala 1, orientación 0, rotación automática, modo nocturno 2, idioma del sistema es-ES y sin idioma propio de la beta. Ubicación y notificaciones denegadas. Cero túneles. YUKU en primer plano, en el acceso. Se comprobaron las firmas v1/v2/v3 y el mismo certificado que en 165. Tras `adb -d install -r` del paquete HTTPS de R8d se verificaron código 168 y SHA-256 `247B0840E105A0C0BF6871B056607D8EC01FF6A3CDCAC92EE7182C7CF6CF05F0` en la copia instalada. Se conservó la instalación existente.

La primera entrada Free mostró carga y después un error recuperable de conexión. En paralelo, se confirmó el servicio aislado TravelCompanion Beta en Render, SHA `9b4849baf6b65674b5adb9f5c6e6b35d1c097d24`. Salud y disponibilidad devolvieron 200 con base correcta en `/health/ready`. Reintentar desde la misma pantalla abrió el mapa. No se aisló la causa del primer fallo. Las lecturas auxiliares de V7, V14 y V21 coincidieron con el cierre de R7 en revisiones 14, 12 y 13, fechas, identificadores, bases y actividades. Se verificaron los tres cierres 204 y las relecturas 401. Ver `access`, `es100-load`, `es100-timeout` y `es100-t` en `artifacts/beta06/physical/m11-00/r10/physical`.

### R10-02 y R10-04 · Mapa Free en el Samsung

En las cuatro combinaciones se comprobaron cartografía y toques directos sobre los marcadores. Tokio mostró 2 gratis y 64 con pase. Se abrió Ueno 35/66, se cerró y se tocó directamente un candado del grupo ampliado, 58/66. En Kioto, 2 gratis y 63 con pase, se abrió Kawaramachi 12/65 y el restringido 24/65. El símbolo se mantuvo al pasar de azul o rojo a dorado. La ficha correspondiente quedó debajo del pin, sin nombre ni detalle del lugar en las restringidas. Osaka mostró 0 gratis y 65 con pase. Se vio la acción de 30 minutos. Evidencias `es100`, `es150`, `en100` y `en150`, sufijos `t`, `k`, `free`, `locked` y `o` u `osaka`.

En el rectángulo de R7-04 se identificaron 129 filas de azul en ES y EN normales (y = 658–786) y 130 al 150 % (767–896). Se usaron recortes de 1440 × 2791 con origen en y = 149. Con texto ampliado la cabecera dejó espacio para el pin de Ueno.

**Muestra táctil.** A 600 dpi, 48 dp equivalen a 180 px. Tras cerrar la ficha y ampliar tres niveles desde la posición centrada, el árbol Android situó el marcador de Ueno en `[630,1245][810,1425]` de la pantalla completa. Se ensayaron las nueve combinaciones de x = 630, 720, 809 e y = 1245, 1335, 1424, volviendo al zoom y verificando los límites antes del siguiente toque. Las nueve abrieron la misma ficha 35/66. Evidencia `hit-*` y `zoom-*`. Se muestreó un marcador gratuito aislado en español al 100 %. Esto no acredita todos los pines ni las zonas solapadas.

### R10-03 · Navegación y salida de Free

En Tokio, el toque sobre el grupo superpuesto abrió el gratuito de Ueno. Las flechas pasaron de 35/66 a 36/66 y de vuelta. El dorado siguió la selección y se conservaron tilde y candado. El cierre devolvió los colores de acceso y funcionaron ambos controles de zoom. Se pasó por Kioto y Osaka y se volvió a Tokio. Ver `es100-next`, `es100-prev`, `es100-zoomout` y `es100-o`. Osaka sin gratuitos sigue teniendo lugares con pase. La ciudad sin ningún lugar corresponde a R8-01 en laboratorio.

Tras salir de V21 se repitió cinco veces Crear mi viaje → Mapa → Cambiar PIN en español al 100 %. Se verificó el mismo proceso al entrar y al volver al acceso en las cinco vueltas, sin restituir la agenda privada. La primera incluyó Atrás en el acceso y reapertura de la beta. En la quinta se cortó la red solo a la beta y se tocó dos veces Cambiar PIN. Se confirmó la denegación durante la salida y el restablecimiento del acceso a red. Ver `cycle-1-map` a `cycle-5-map` y sus respectivos `-login`.

Se compararon los manifiestos `candidate-after.sha256` de R7 y R8d. Coinciden 381 de 385 entradas, incluidas las nueve rutas con FreeMap. Cambiaron BuilderTripDeletionFlow, BuilderSetupViewModel, DayPlannerViewModel y ScheduleViewModel. R8-01 sigue siendo evidencia de laboratorio de 165. No se asigna al 168 una prueba de ciudad vacía que no se ejecutó en ese binario.

### R10-05 · A01 y V7

En español, escala normal, el PIN de V7 abrió D1 con Sakura QA Centro A, Ueno Galería QA 09 y Visita QA V7. D3 mostró la cena única del 12/05/2027 a las 19:00. Se añadió el sufijo temporal de R6-05 y se guardó una vez. Otra sesión confirmó revisión 14 → 15, tres actividades únicas y una sola cena. Tras cerrar y volver a entrar por PIN, la cena apareció una vez con el cambio. Al retirar el sufijo y guardar una vez se verificó la transición 15 → 16 y la huella original. Las huellas de ID, bases, agenda modificada y agenda final coincidieron con las de R6-09. Cada lectura independiente comprobó cierre 204 y rechazo 401 del token cerrado. Evidencia `v7-first`, `v7-cena`, `v7-saved`, `v7-relogin` y `v7-restored`.

En Editar itinerario se modificó localmente la dirección de la base. Cancelar devolvió a la agenda en el mismo proceso. Al volver al formulario se leyó la dirección original. El caso con caducidad inducida corresponde al laboratorio de R8. En Planificar, desde D3 solo se ofrecían ventanas que cabían en el viaje. Desde D1 se seleccionaron los siete días, se reconocieron los tres planes existentes y se generaron 27 ideas. Desmarcar la primera actualizó el botón de 27 a 26. Se descartó la propuesta. Evidencia `v7-setup`, `v7-draft`, `v7-cancel`, `v7-reread`, `v7-plan`, `v7-window`, `v7-proposal`, `v7-unchecked` y `v7-discard`. El alta y la aceptación en un viaje remoto nuevo siguen pendientes.

### R10-06 · V14 y S08

En inglés al 150 %, al entrar desde Free por PIN, la primera vista mostró «Tokyo», actividades y el aviso genérico `UxActionFailed`. Faltaban la base y la acción Planificar. Al reintentar en la misma sesión aparecieron Sakura QA y Plan your days. Se parece al caso de V7 en R6-08. La escala y la red no se aislaron como causa. El registro de Android del proceso no permitió recuperar la excepción de la app. Para identificarla haría falta el evento `viewmodel_load_failed` del diario privado. No se compartió ningún diagnóstico.

Se comprobó Tren Tokyo Kyoto de 09:00 a 11:15 en D5 con base Kamo QA. D7 y D8 conservaron Kamo QA, y D10 Namba QA y visitas de Kioto por la mañana. Se abrió Gion Galería QA 27 en la fecha correcta, se amplió la cartografía y se desplazó el detalle. El botón Documents partió su texto dentro de la palabra. El pin de Google Maps en esa ficha expuso un rectángulo de 109 × 150 px, por debajo de 180 × 180. En Gion no se midió la superficie efectiva fuera del rectángulo. Ver el contraste de R10-04 en V21. Los controles de volver y zoom midieron 180 × 180. El calendario permitió recorrer la lista con la zona Asia/Tokyo y la acción inferior visible. No se usaron las funciones de compartir, exportación ni importación. La búsqueda conservó 130 caracteres, mostró el estado vacío y Clear query de 180 × 180. Tras borrarla reapareció el texto de ayuda y Gion devolvió la visita de D10.

Evidencia `v14-d1`, `v14-current`, `v14-5`, `v14-7`, `v14-8`, `v14-10`, `v14-gion-detail`, `v14-detail-end`, `v14-calendar*`, `v14-130` y `v14-query`. Se excluyó `v14-d7`, que en realidad mostraba D3. El cambio entre semanas se repitió comprobando la fecha seleccionada en el árbol Android. Se cerró la sesión y se verificó la restauración del idioma del paquete.

En un segundo acceso a V14, después de las cinco salidas de Free, D1 ya mostró Sakura QA, Planificar y las actividades de Marunouchi sin tener que reintentar (`v14-es100`). Fue en español al 100 %, con otro estado de caché. No permite atribuir el fallo al idioma o a la escala ni darlo por resuelto. Si se repite, buscar el tipo de excepción y los métodos del [evento `viewmodel_load_failed`](../../src/TravelCompanion.Mobile/ViewModels/ViewModelBase.cs#L151) y compararlos con el incidente del 19/12 alrededor de las 21:44 CET, sin adjuntar el diario completo ni credenciales.

### R10-06 · V21, desconexión y reconciliación

V21 abrió D1 con Sakura QA. La copia de las 20:02 se actualizó a las 21:51. Con acceso a red denegado solo a la beta, se intentó actualizar de nuevo. Se vio «Descarga incompleta» con la hora de la copia válida. Se abrieron D7 y D8 (Sakura y Kamo), D14 y D15 (Kamo y Namba), D18, D20 y D21 (Ueno) sin acceso al servidor. Eran días no abiertos desde la nueva descarga, en una instalación que ya había utilizado V21. D20 conservó la cena fija de las 19:00. Se verificó la restricción antes y después del recorrido y se restableció el permiso. La copia completa volvió a quedar disponible a las 21:53. Ver `v21-first`, `v21-first-copy`, `v21-cut`, `v21off-*`, `v21-offline-dinner` y `v21-reconnected`. El corte en el teléfono se aplicó antes de solicitar la actualización. El corte en mitad de la respuesta se hizo en el laboratorio de R8.

Se editó el título de la cena con la red de la beta bloqueada. Guardar devolvió un error, conservando el borrador. Con el acceso restituido, antes de reintentar, otra sesión confirmó revisión 13 y una cena sin cambios. Un reintento manual llevó la revisión a 14 y restituyendo el título se llegó a 15. Los tres contrastes HTTPS confirmaron 86 actividades únicas, las mismas cuatro bases y una sola cena. Las huellas inicial, temporal y final coinciden con R6-09. Se guardó la copia final a las 21:55. Al volver del segundo plano se mantuvo el día 20 con Ueno QA. Evidencia `v21-unsent`, `v21-preserved`, `v21-edit-applied`, `v21-restored`, `v21-final-copy` y `v21-resume`.

### R10-04 · Área táctil en una actividad de V21

En Ueno Galería QA 11, español al 100 %, Android informó `[667,330][776,480]` para el marcador nativo. Se ocultó el globo antes de cada toque y se comprobó su reaparición. Respondieron las cuatro esquinas y los cuatro puntos medios de un cuadrado de 180 × 180 px, más el centro. Coordenadas de pantalla x = 631, 721, 810 e y = 315, 405, 494, con el centro en (721, 406). También respondieron x = 633, 649, 790, 809 en y = 406. Ver `v21-pin` y los pares `off-*` y `hitdetail-*`.

Los límites anunciados por Android subestiman la superficie que responde en este caso. La muestra no permite declarar un defecto de tamaño ni certificar el área completa o todas las fichas. TalkBack no se ejecutó por indicación del titular.

### R10-07 · Reconciliación y devolución

Se comprobó de nuevo el mismo SHA de API de beta, salud y disponibilidad 200 y base disponible. Tres sesiones auxiliares HTTPS contrastaron identidad, fechas, agenda y configuración. Las huellas abreviadas de identificadores, segmentos y actividades de R6-09 coincidieron al inicio y al final. Las revisiones avanzaron al editar y restituir. Cada cierre auxiliar dio 204 y la lectura posterior con el mismo token, 401.

| Viaje existente | Revisión inicial → temporal → final | Actividades únicas | Bases | Resultado |
|---|---|---|---|---|
| V7 · 10–16 mayo 2027 | 14 → 15 → 16 | 3 | 1 | Una cena, con el título inicial tras restituir. |
| V14 · 1–14 junio 2027 | 12 sin cambios | 59 | 3 | Se recuperó la carga. Sin escrituras de agenda. |
| V21 · 1–21 julio 2027 | 13 → 14 → 15 | 86 | 4 | El envío fallido dejó la revisión en 13. Un reintento efectivo y una restitución. |

A las 22:01 CET se cerró V14 y se comprobó el acceso con el PIN vacío (`closing`). APK 168 y SHA-256 instalado iguales a R10-01. Idioma del paquete restituido a `[]`, escala normal, densidad, resolución, modo nocturno y rotación originales. Ubicación y notificaciones siguieron denegadas. Red permitida para la beta, cadena temporal desactivada, cero túneles inversos. No se borraron datos del paquete ni se enviaron diagnósticos.

El manifiesto local `r10/physical/series-168.sha256` incluye 177 capturas y recortes, con SHA-256 `CFEDE6C0ECAB29ADD6D9D837A0CE4EACAAB9B7CB69CD5C66519D2CA2C3AC92ED`. El inventario incluye tomas de control. Solo las identificadas en cada recorrido sustentan sus conclusiones. R10 usó el APK de R8d sin recompilar ni modificar las fuentes de la app. R9 conserva el resultado automatizado por separado.

**Verificación del expediente.** Desde la base `2d0ac8c4df33531e53d72be65dd4b6c4c177beb6` y los parches de R8d y R9 se reconstruyeron 385/385 insumos de aplicación y 120/120 de pruebas y auxiliares. Se cotejaron los manifiestos y las huellas de los APK, parches, TRX y capturas locales. Se verificaron los enlaces locales del documento, los 36 controles, la comprobación inversa de los parches con `git apply --reverse --check` y `git diff --check` en src, tests y este informe. Sin cambios de código en R10.

## R9 · S06, entrega de una respuesta anterior

El corte de R8-06 ejercitó una cancelación. Esta ronda complementa la comprobación en el almacén que usa la preparación sin conexión, con datos sintéticos y sin cambiar el APK 168.

| ID | Flujo y condición de salida | Comprobación | Estado |
|---|---|---|---|
| R9-01 | Una respuesta completa de A entregada cuando B ya está activo no devuelve datos utilizables ni publica la agenda de A. | MobileBootstrapStore.RefreshResultAsync con cambio de titular, otro viaje del titular o renovación de sesión. Comprobar memoria, copias por destino y relectura. | Pasan 4/4, incluido el control sin cambio. |
| R9-02 | Una respuesta de agenda parcial de A que llegue tarde tampoco sustituye los datos de B. | MobileBootstrapStore.RefreshItineraryAsync con la misma matriz. Observar eventos y persistencia. | Pasan 4/4, incluido el control sin cambio. |
| R9-03 | Un rechazo de autenticación de A después del cambio no caduca la sesión B. | Entregar un 401 tardío y verificar acceso, agenda y caché de B. | Pasan 4/4, incluido el control sin cambio. |

### Evidencia de entrega tardía en el cliente

- El [doble del cliente de API](../../tests/TravelCompanion.Mobile.SyncHarness/SyncDependencies.cs) toma la respuesta antes de esperar. La devuelve incluso si se cancela internamente la operación. En las [pruebas](../../tests/TravelCompanion.Mobile.Tests/MobileBootstrapConcurrencyTests.cs) se libera la respuesta cuando el contexto nuevo ya dispone de su propia agenda. El consumidor espera hasta el final. Se evitó editar B para que una invalidación por escritura no ocultara un fallo de aislamiento.
- Se usaron [los métodos de la app](../../src/TravelCompanion.Mobile/Services/MobileBootstrapStore.cs), incluida la lectura que comparte [la preparación sin conexión](../../src/TravelCompanion.Mobile/Services/OfflineTripPreparationService.cs#L40). La revisión 9 de A era mayor que la 3 de B. Los tres cambios fueron cierre y cambio de titular, otro viaje del mismo titular y nueva sesión para el mismo viaje. Se comprobaron los datos en memoria, los eventos y las copias serializadas al reiniciar el almacén, por separado para destino explícito y automático. Se comprobó también que una respuesta 401 anterior no invalidara B.
- En los tres controles con sesión estable sí se aceptaron los datos válidos de A y se procesó la caducidad cuando correspondía. La prueba nativa de R8-06 sigue acreditando solo el corte de transporte. La entrega tardía y el cambio entre viajes del mismo titular se comprobaron con los almacenes reales y dobles de red, sesión y almacenamiento. No se verificó la entrega en la interfaz del Samsung.
- Release, caché de NuGet local y salidas separadas. `dotnet test tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj -c Release --verbosity minimal --filter "FullyQualifiedName~Late_itinerary_response|FullyQualifiedName~Late_unauthorized_bootstrap"` pasó 12/12. Se repitió sin filtro para Mobile y Shared. Pasaron 1131/1131 y 122/122, sin omisiones. Los 12 casos se verificaron en ambos TRX móviles y se cuentan una vez.
- Se cotejaron los 385 insumos del APK 168 y las 120 fuentes de pruebas y auxiliares antes y después. Se reconstruyeron desde Git la instantánea R8 y los dos cambios de pruebas R9. Para reproducir la última, aplicar `r9-sync-tests.patch` sobre las fuentes de R8d. El binario y las pruebas nativas del 168 siguen siendo los de R8. Esta ronda no modifica la app ni el backend.

| Archivo local bajo `artifacts/beta06/physical/m11-00/r9` | SHA-256 |
|---|---|
| `r9-sync-tests.patch` | `D4C0367486A26DE89D3D640D536988EA14AF6C7DD152CF21C35677102000581F` |
| `candidate-after.sha256` | `FC071F7F7F5C3450780E654BD80DE2C1465E4ED653C2E1F82569458DB6E51579` |
| `tests-after.sha256` | `A5C1FD1BE8F515773FDBE61FD606252E90450E3A3F11C8988E6022B7EFAFAA4D` |
| `mobile-final.trx` | `BB92ECFB819C9E4F468E349334AB4B3CF65C3AA248AAE4C0ECD36DD6EFF0E765` |
| `races-final.trx` | `DD930EFD280AF5DD0CAC8C6A3D4198AF53630F791C5AB28E854C0A723074246E` |
| `shared-final.trx` | `41A97EF31603A54D6E48F1E2BCAEEB72AEE0CB7A58382FF68B6158F7CB7638B1` |

## R8 · Laboratorio de M11-00

| ID | Condición de salida | Flujo | Automática | Pantalla |
|---|---|---|---|---|
| R8-01 · S02 | Entrar en una ciudad sin ningún marcador y recuperar otra ciudad. | Mapa Free, catálogo de planificación interno. | Lógica R7. | Pasa en `.review` 165, ES y EN. Fondo sin cartografía. La matriz de mapas reales se verificó en el Samsung. |
| R8-02 · S06 | No enviar Guardar ni Reintentar si la sesión perdió la edición mientras se editaba el hotel. Conservar el formulario y el flujo de alta autorizado. | BuilderSetupViewModel y página de configuración. | Se reprodujeron cinco fallos. Pasan 24/24 en 166. | Pasan Guardar y Reintentar con caducidad en 167. Ver R8-07 para Cancelar. |
| R8-03 · S06 | No enviar el borrado si cambió el viaje o si se perdió el permiso durante la confirmación. | ScheduleViewModel y flujo de borrado. | Se reprodujeron tres fallos. 28/28 junto a R8-03b en 166. | Pasa la caducidad durante la confirmación en 167. |
| R8-03b · S06 | No enviar el borrado de una reserva individual si cambió el viaje o si se perdió el permiso durante la confirmación. | Agenda y reserva. | Se reprodujeron tres fallos. Regresión conjunta en verde. | Pasa la caducidad durante la confirmación en 167. |
| R8-04 · S06 | Verificar caducidad, revocación y solo lectura con acceso previo y datos sintéticos. Ninguna aplicación indebida de propuestas. | PIN, agenda y planificación. | R5 y R7. | Pasan los tres casos en `.review` 167. |
| R8-04b · S06 | Un 403 «upgrade» al aplicar una propuesta no debe dejar Añadir habilitado al volver del pase. Renovar las opciones antes de volver a enviar y conservar la clave de un acuse incierto. | DayPlannerViewModel. | 88/92 antes y 92/92 después. | Falla en 166. Pasa en 167 con solo lectura. Revisión sin cambios. |
| R8-05 · S05 | Interrumpir una transferencia ya iniciada. Conservar la copia anterior y permitir un reintento completo. | Preparación de la agenda. | Cancelación comprobada. | Pasa con V7 en `.review` 165 y V21 en `.review` 167. |
| R8-06 · S06 | Recibir una lectura iniciada en A tras cambiar a B. No mezclar viajes al volver o reanudar. | Preparación, cuenta y agenda. | R9 comprueba la entrega efectiva en el almacén con las fuentes del 168. | Parcial en 167. Se canceló la lectura antes de la entrega. |
| R8-07 · S06 | Cancelar la edición de un viaje pago después de caducar y también con permiso vigente. Regresar sin caída ni guardado, manteniendo las salidas existentes de alta y Free. | BuilderSetupViewModel.CancelAsync, navegación Shell. | 27/32 antes y 32/32 después. | Caída en 167. En 168 pasan sesión vencida, edición y guardado vigentes y Cancelar en Free. |

### R8 · Entorno, ciudad vacía y corte efectivo

19 de diciembre de 2026. AVD temporal Yuku_R8, imagen local Google Play API 36 x86_64, Android 16, perfil Pixel 6, 1080 × 2400 a 420 dpi, sin cuentas de Google. Se usó exclusivamente el emulador para estas pruebas. API en `127.0.0.1:5289` con `InternalReview`, `InternalTesting__Enabled=true`, `InternalTesting__PlannerCatalog=true`, catálogo de beta desactivado y cuatro PIN temporales. PostgreSQL 17.10 nuevo con SCRAM en loopback. Se comprobaron `--check-launch`, salud y disponibilidad en 200 y base disponible. Sin ventas, envíos, OpenAI, Google Places ni rutas reales. La API se publicó localmente desde la base de R5 sin editarla. SHA-256 de la DLL de laboratorio `A6D8CDD70450C9511DB7433ED4563D30DB73C4D7D91B4C12B87F484035ED3582`. El rechazo de una configuración con sección de beta remota se resolvió usando solo el perfil interno.

Se recompiló el 165 para `com.yuku.travelcompanion.review` con los mismos 385 insumos de R7 y `TravelCompanionInternalTesting=true`. Los intentos de limitar la arquitectura a x64 fallaron con NETSDK1047 y NU1101. Se usaron las dos arquitecturas normales. Release con 210 advertencias XC0025, cero errores. Se comprobaron el origen de loopback y la ausencia de los dos orígenes remotos en ambas DLL. APK local `r8/TravelCompanion-review-165.apk`, SHA-256 `6960FCBB3116AE062F5D0407E92BAAFE1F605FC8FCDBE8F1E55BEF222D2EA34D`, verificado tras instalar. Paquete distinto del Samsung.

- **R8-01.** En instalación nueva, Crear mi viaje → Cancelar en el formulario → Mapa. Tokio mostró 1 libre y 61 con pase. Osaka mostró «0 places» y «0 lugares» sin ficha anterior, conservando el acceso al itinerario. Kioto volvió a mostrar 1 libre y 60 con pase en ambos idiomas. Evidencia local `r8/physical`, prefijos `en-empty`, `es-empty`, `en-kyoto` y `es-kyoto`. La cartografía no cargó en el emulador, de modo que estas capturas solo acreditan el estado vacío y la recuperación del panel.
- **R8-05.** La preparación conjunta por script fue rechazada por la revisión automática. Por la interfaz se creó un viaje de siete días en Tokio, del 19 al 25 de diciembre de 2026, con Sakura QA y dirección manual. En el primer intento de corte se reutilizó una conexión ya abierta y se guardó una copia completa a las 20:43. Se descartó ese intento como prueba de interrupción. Se cerró la conexión previa reiniciando solo la API temporal. Un adaptador local para las dos lecturas de preparación, `r8/cut.cjs`, devolvió el estado de sincronización íntegro y cortó la respuesta HTTP 200 de la agenda tras escribir 50.713 de 101.427 bytes. Se vio «Descarga incompleta» con la hora de la copia previa. Al quitar el túnel se abrió D3 y se conservó Sakura QA. Al restablecerlo se volvió a descargar y se vio «Listo sin conexión» a las 20:44. Evidencia `v7-mid-cut`, `V7-mid-off3`, `V7-mid-retry` y `cut.log`. Las cifras proceden de la escritura del adaptador. No son un conteo de bytes leídos por Android. No se afectó Render.
- **R8-05 en V21.** En `.review` 166 se cargaron por interfaz 21 días del 19/12/2026 al 08/01/2027, cuatro alojamientos, traslados en D8, D15 y D18 de 15 a 16 y una cena fija en D20 a las 19. Se actualizó a 167, se reingresó con PIN y se guardó una copia a las 21:05. El adaptador registró `sync-state` 304 y `bootstrap` 200 con 54.263 de 108.526 bytes escritos. Android avisó de la descarga incompleta y mostró la hora anterior. Sin túnel a la API, D7/8, D14/15 y D18 mostraron las bases Sakura, Kamo, Namba y Ueno en el orden previsto. Se leyeron los tres trenes, la cena y D21. Se restauró la conexión y se actualizó la copia a las 21:07. PostgreSQL conservó revisión 5 y cuatro actividades. Evidencia `cut21.log`, `V21-firstCopy`, `V21-mid-cut`, `V21-off*` y `V21-mid-retry`. Es una prueba de recuperación con un itinerario reducido. FIN-01 requiere las altas en el entorno remoto y el recorrido completo.

### R8 · Pérdida de permiso en formularios y confirmaciones

La [configuración](../../src/TravelCompanion.Mobile/ViewModels/BuilderSetupViewModel.cs) comprobaba la identidad y el viaje pero no volvía a consultar el permiso de edición. En cinco casos falló la prueba de cero envíos tras perder el permiso, incluidos Reintentar y la pérdida durante la lectura del token. Los casos de [borrado](../../src/TravelCompanion.Mobile/Services/BuilderTripDeletionFlow.cs) reprodujeron tres intentos de envío indebido por flujo al caducar, revocar o pasar a solo lectura, incluso sin cambiar de titular o viaje. Son solicitudes simuladas del cliente. El control de permisos del servidor sigue siendo obligatorio y no se observó una escritura indebida en PostgreSQL.

Se preserva el borrador al denegar el guardado. [La agenda](../../src/TravelCompanion.Mobile/ViewModels/ScheduleViewModel.cs) comprueba contexto, permiso y viaje después de las esperas, incluida la confirmación. Se mantienen los casos autorizados de Free y PIN. Con Release y filtro por clase, `BuilderSetupViewModelTests` pasó de 19/24 a 24/24 y `BuilderTripDeletionFlowTests` de 7/10, después 10/13 al incluir reservas, a 28/28 con los casos finales. TRX de `r8/case02-{before,after}` y `r8/case03-{before,item-before,after}`. Los 176 casos enfocados del candidato 166 pasaron. También 1107/1107 de Mobile y 122/122 de Shared, sin omisiones. Los casos enfocados forman parte del total.

### R8 · Candidato 166 y diferencia entre paquetes

Base `2d0ac8c4df33531e53d72be65dd4b6c4c177beb6` con cambios locales. Se repitieron los comandos de R5 con código de versión 166 y carpetas de compilación separadas por perfil. Los casos enfocados corresponden a BuilderSetupViewModelTests, BuilderTripDeletionFlowTests, FreeMapViewModelTests, OfflinePreparationTests y DayPlannerViewModelTests.

- **Beta HTTPS.** Compilación Release desde carpeta nueva, 210 advertencias XC0025 y 0 errores. Firma v1/v2/v3 con el certificado previo, paquete, destino 36, mínimo 23, sin tráfico en claro ni receptores propios. Se comprobaron 106 bibliotecas AOT por arquitectura, DLL móvil idéntica en arm64-v8a y x86_64, recorte, origen de beta sin el principal, encuadre y comprobaciones de permiso. El APK se instaló y se verificó por hash en el AVD. Llegó al acceso en inglés, sin iniciar sesión (`r8/physical/standalone-166`). Se sustituyó antes de probarlo en el Samsung.
- **Laboratorio.** La primera compilación falló durante AOT para x86_64 por falta de memoria. El reintento incremental produjo un APK firmado, pero la aplicación se cerró antes de mostrar la interfaz con `UnsatisfiedLinkError` para `MauiApplication.n_onCreate`. Se descartó la huella `D13AA9CE9363F4301F410492E18D2B415474FA1F9CA0C73F1F1FF8A0D5CE4EEE`. En el APK descartado la biblioteca x86_64 `libxamarin-app.so` medía 268.048 bytes, frente a 539.712 en la revisión 165. Esa diferencia por sí sola no identifica la causa.
- **Recompilación limpia.** Con carpetas nuevas en el disco de laboratorio, `-p:_DisableParallelAot=true` y dos procesadores para el proceso de compilación, Release terminó con 210 advertencias XC0025 y 0 errores. `r8b/clean/TravelCompanion-review-166.apk` pesa 41.709.103 bytes. SHA-256 `1E157AF210A074344BF7258220AD0550803FF2DF36B17918D5AE8C237FB6E63C`. Se verificaron firma v1/v2/v3, 106 bibliotecas AOT por ABI y origen local. Arrancó tras la actualización, permitió reingreso con PIN y recuperó la copia de V7.
- **Reproducción.** Los parches se verificaron en reversa y se reconstruyeron desde Git en memoria los 22 archivos cambiados. Se comprobaron 385/385 insumos y 120/120 fuentes de pruebas y auxiliares.

| Archivo local bajo `artifacts/beta06/physical/m11-00/r8b` | SHA-256 |
|---|---|
| `TravelCompanion-beta-166.apk` | `E8C9ADC91B4C9004AA52DA3E421A68488DC479C0180CCBDE578573E65D3CE57E` |
| `mobile-166.patch` | `5C2C7B18ACAE072210133D44D58098E7C9C43BF5B3083E0823EE16714226D2EE` |
| `new-map-166.patch` | `1C13E4C4EF1EFE4DB28B6355A7A6B5624B3C655B4BE14DF152A24FE70B677389` |
| `new-test-166.patch` | `3F51C54D3C776C1C5B64FD41051DB6BD14842E3AD612239C4D80CEAED1038573` |
| `eol-166.json` | `3D162553393A9E729C630994C3B844B5AAA76D3C77CC2574A8BF7200F59F0837` |
| `candidate-after.sha256` | `93BAC8283CDAFA78D2B3C0D7C22C7C8373B708F63FE0CCCCAD67AEB65AE74000` |
| `tests-after.sha256` | `9B5907C1D8A3532DB746444CD583C095911FF61DC08D1977B18C34A1674D8CC0` |
| `focused.trx` | `268E1518F03AB87641C2F0AB969935C4BE78CF504483B487C7DB58C3FCDDF3AE` |
| `mobile-final.trx` | `470E97D018BCCCD85B462D5413F997338A8E6343EEEB8656A42C661870D4A9C8` |
| `shared-final.trx` | `906396504B338173A07F367E8F7B4E77B256F752829124B55F97591406AB8193` |

### R8 · Candidato de laboratorio 167, descartado para el teléfono

- **Propuesta y solo lectura.** En 166 se abrió una propuesta de cuatro ideas de Tokio para D2 de V7 y se cambió la sesión a solo lectura en la base desechable. La API rechazó aplicar, abrió el pase y no hubo altas. Al volver, «Añadir 4 ideas al viaje» seguía habilitado hasta actualizar. Evidencia `readonly166`, `readonly-back`, `readonly-retry`, `ro-menu` y `ro-sync-menu`. El [planificador](../../src/TravelCompanion.Mobile/ViewModels/DayPlannerViewModel.cs) invalida las opciones tras la denegación, conserva la operación pendiente si el acuse era incierto y distingue la cuota. Los cuatro fallos de `case04b-before.trx` pasan en `case04b-after.trx`. Los 92 incluyen Free, PIN y respuesta perdida.
- **R8-04 y R8-04b.** Con 167, acceso nuevo con PIN y propuesta pendiente recuperada, la captura `proposal167-prev` y el árbol nativo mostraron Añadir habilitado. Se repitió el cambio a solo lectura. Tras volver del pase, el árbol dio `enabled=false` para Añadir. Tocar el botón, actualizar y reintentar no volvió a habilitarlo. Con otra sesión, se adelantó su vencimiento a antes de confirmar la propuesta. Apareció «Tu sesión venció», Añadir se deshabilitó y Atrás llevó al acceso. En una tercera sesión se revocó el pase con la propuesta abierta. PostgreSQL mostró el cambio a `BuilderReadOnly`. Añadir volvió a estar deshabilitado y, tras sincronizar la agenda, el menú no ofreció editar ni eliminar. En los tres casos V7 siguió en revisión 1 con cero reservas y cero comprobantes de aplicación. Evidencia `readonly167*`, `session167*` y `revoke167*`. En este ensayo la propuesta retenía el aviso de guardado pendiente incluso después de una denegación. Revisar la claridad del aviso sin perder la posibilidad de consultar un acuse incierto.
- **R8-06.** La lectura de V21 quedó retenida en `delay.cjs` durante el cambio de cuenta. El socket se cerró a los 4.568 ms, antes de terminar el envío. El reingreso de V7 se verificó a los 11.100 ms. Al liberar la respuesta a los 16.625 ms ya estaba cancelada. V7 mantuvo su copia anterior de las 20:55 y su límite del 25/12, incluso al enviar la app al fondo y reanudarla. Evidencia `delay.log` y `delay167-*`. Se comprobó la cancelación en el transporte. No se puede afirmar que Android procesara una respuesta tardía de V21 con V7 activo.
- **R8-02, R8-03 y R8-03b.** Se acortó la vida de tres sesiones nuevas de V21 por separado y se descargó el estado antes de cada prueba. No se cambió el reloj. El observador local `watch.cjs` aceptó solo las lecturas necesarias, cerró las conexiones y registró el método de las demás solicitudes sin datos del usuario. En cada caso se verificó `sync-state` 200 antes del vencimiento. Con el diálogo de eliminar itinerario abierto se esperó la caducidad y se confirmó. Se repitió con el tren de D8. En el formulario de hotel se modificó la dirección, se guardó tras vencer la sesión, se reintentó y se comprobó el borrador. Sin PUT, POST ni DELETE en el observador. Solo hubo lecturas, incluidas cuatro GET ajenas al adaptador que recibieron 503 durante la navegación a D8. PostgreSQL conservó revisión 5 y cuatro actividades. El editor individual se podía abrir desde la vista anterior a la caducidad. Guardar pidió reabrir el editor y Atrás llevó al acceso. Evidencia `watch.log`, `trip167-*`, `stay167-*` y `train167-*`. La denegación en el cliente también se comprobó con delegados de API en las pruebas de unidad.
- **R8-07.** Tras Guardar y Reintentar, Cancelar en el hotel cerró la aplicación a las 21:15:23. Android registró una excepción en el hilo principal, `ArgumentException` en la ruta `//main/schedule` desde `BuilderSetupViewModel.CancelAsync`. Se conservó la traza filtrada en `cancel167-stack.txt`. Con una sesión válida el mismo botón volvió a la agenda y la dirección original seguía intacta. **No instalar el 167 en el Samsung.**

Ambos APK 167 se compilaron en directorios nuevos con `--no-incremental`, `-p:_DisableParallelAot=true` y `DOTNET_PROCESSOR_COUNT=3`, con 210 advertencias XC0025 y 0 errores por perfil. Se comprobaron firmas v1/v2/v3, los orígenes distintos por perfil y 106 bibliotecas AOT por arquitectura. Se verificaron 22 archivos cambiados, 385 insumos y 120 fuentes de pruebas y auxiliares. Pasaron 180 pruebas enfocadas, 1111/1111 de Mobile y 122/122 de Shared. Solo se ejecutó el paquete local 167 en el emulador.

| Archivo local bajo `artifacts/beta06/physical/m11-00/r8c` | SHA-256 |
|---|---|
| `TravelCompanion-beta-167.apk` | `E356E7E622F5E8D9DCF386203D8C891D6A5276A566D2A9C08D3E9124B1395A1C` |
| `TravelCompanion-review-167.apk` | `57B47E05FB9D9FB1C7C4BB216357FCE52BF82DC40B4C58E46401635353772C0D` |
| `mobile-167.patch` | `9601E5A33C666C85F16F212941EE631012804E5294D587AEFA2E60F5DEBC0424` |
| `new-map-167.patch` | `1C13E4C4EF1EFE4DB28B6355A7A6B5624B3C655B4BE14DF152A24FE70B677389` |
| `new-test-167.patch` | `3F51C54D3C776C1C5B64FD41051DB6BD14842E3AD612239C4D80CEAED1038573` |
| `eol-167.json` | `6E1EEC05A3CC28798D6D667012ABC9DEE0FF5F55C182DED9882F4028DA279308` |
| `candidate-after.sha256` | `64F5539A3EB15E02233DC7F80F41998B4D0D2B98F4420EA0FEF7A556BD697210` |
| `tests-after.sha256` | `F2323BDCCCC5907124C8AD7665FA74D607B941A8A66F0938F547565363818741` |
| `focused.trx` | `928EE607D4C4509DB171CEF1F320CD0A5BF12726DC9F33A182F1A7C59A1BACA2` |
| `mobile-final.trx` | `7F85E11B1D6C2D79D22D90E65272D8EDD636990567E66E19C577C2FEE10DF344` |
| `shared-final.trx` | `154CAE8D9D7CC7878F3AB86E518584C3139C7634F5BDF2ECB9949721ACAC13D4` |

### R8 · Salida del formulario y candidato 168

**Qué cambió.** Al cerrarse el formulario, la vista de abajo puede invalidar la sesión. [Shell](../../src/TravelCompanion.Mobile/AppShell.xaml.cs) deja de ofrecer las pestañas principales en ese estado. [Guardar y Cancelar](../../src/TravelCompanion.Mobile/ViewModels/BuilderSetupViewModel.cs#L494) ahora comprueban el contexto y la caducidad después de cerrar la ventana modal. Si la sesión terminó, vuelven al acceso. No redirigen una sesión nueva de otro contexto. Los [casos de navegación](../../tests/TravelCompanion.Mobile.Tests/BuilderSetupViewModelTests.cs#L127) pasaron de 27/32 a 32/32. Los dobles comprueban la ruta elegida. La reproducción de la excepción interna de Shell corresponde al dispositivo virtual.

**R8-07 en Android.** Se instaló `.review` 168 sobre 167 y se cotejó el SHA-256 de `base.apk`. V21 recuperó su copia y su revisión 5. Con el mismo observador de R8-02, la API devolvió el estado actualizado en 200 y se cambió una dirección sintética antes de la caducidad. Después de vencer, Guardar y Reintentar conservaron el borrador sin escribir. Se restableció el acceso directo a la API de laboratorio. Cancelar devolvió al inicio con el mismo PID y sin caída. Tras reingresar con PIN seguía la dirección original. Con la sesión vigente, Cancelar volvió a la agenda sin cambio de revisión. Al guardar otra modificación autorizada, la revisión pasó de 5 a 6 y se volvió a leer el valor exacto al reabrir el formulario. La agenda conservó las cuatro actividades. Tras cerrar sesión, Crear mi viaje → Cancelar en Free abrió Mapa curado con 1 gratis y 61 con pase, sin caída. El fondo del mapa del AVD siguió sin cartografía. Evidencia `stay168-*`, `free168-new` y `free168-cancel`.

**Paquetes.** Base `2d0ac8c4df33531e53d72be65dd4b6c4c177beb6` más los cambios locales. Se repitieron los comandos de R5 con versión 168, perfiles separados, compilación limpia y los parámetros de R8 para AOT. Ambos compilaron con 0 errores y 210 advertencias XC0025. Firma v1/v2/v3, 106 bibliotecas AOT por ABI y comprobación de la nueva lógica de salida en los dos APK. El paquete local solo apunta al servicio de laboratorio. En el de beta se verificaron el certificado previo, el manifiesto sin tráfico en claro ni receptores propios de recordatorios y el origen de Render de beta sin el principal. La DLL recortada coincide en las dos arquitecturas y con el binario de compilación. SHA-256 `CC7E454B9CE38474B429BF5945ECA4AD8CA3E8A9B9C58876E74EBBA6C70EA8B6`. En el AVD, `.beta` 168 sobre 166, sin túnel, coincidió con el hash instalado y llegó al acceso en inglés (`standalone-168`). No se usó el paquete HTTPS para las operaciones del laboratorio.

**Regresión Release.** Se ejecutó `dotnet test` con los cinco filtros de R8 y después sin filtro para Mobile y Shared. Pasaron 188/188 enfocadas, incluidas en 1119/1119 móviles, y 122/122 compartidas, sin omisiones. Se comprobaron los 23 archivos de los parches desde la base, 385/385 insumos y 120/120 fuentes de pruebas y auxiliares. Las huellas coinciden antes y después de ambas compilaciones y de las pruebas. No se repitió la suite de servidor en esta ronda de cambios de cliente.

| Archivo local bajo `artifacts/beta06/physical/m11-00/r8d` | SHA-256 |
|---|---|
| `TravelCompanion-beta-168.apk` | `247B0840E105A0C0BF6871B056607D8EC01FF6A3CDCAC92EE7182C7CF6CF05F0` |
| `TravelCompanion-review-168.apk` | `F903ACB95061DD0ACEF0B4BD8C60A69E1E10D0E4383534F84EF63BF61F8D5836` |
| `mobile-168.patch` | `E2DD4CBFFE003EAF8958076663B8361F919F5999373DE270A925BCC6074E6F15` |
| `new-map-168.patch` | `1C13E4C4EF1EFE4DB28B6355A7A6B5624B3C655B4BE14DF152A24FE70B677389` |
| `new-test-168.patch` | `3F51C54D3C776C1C5B64FD41051DB6BD14842E3AD612239C4D80CEAED1038573` |
| `eol-168.json` | `0C72A4009A796287FF57AD0EB1F567F5DF9FB48F1D13160EA271CF964942732F` |
| `candidate-after.sha256` | `FC071F7F7F5C3450780E654BD80DE2C1465E4ED653C2E1F82569458DB6E51579` |
| `tests-after.sha256` | `B003E237A76642382EE4D48B4121F1E450A349427AD2585EAEBD3BF460432225` |
| `focused.trx` | `B4452B2F4DA49F712A5E570AC271EB3F18D32C732D232A58937BE194285FF507` |
| `mobile-final.trx` | `EB87FBFA914DD37DC0EB45E86DD6236078483C55BDA8C4A991DF4ED10D4674EA` |
| `shared-final.trx` | `DCE66ECBBBAE8C1C07BB17FB7273F4092FE24FCA9F48D6D1697CBF94691D6C6E` |

**Expediente local de R8.** Se conservaron 128 capturas del emulador en `r8/physical/series.sha256`, con huella `18BD2B17DC6F5B07E21FA6F529DA503774D7841E63AE7DA5475A89CE323C512F`. El manifiesto `r8/evidence.sha256` incluye 18 archivos de pruebas, adaptadores, registros y traza filtrada. Huella `19EDC9FBD3A240F4E72111F89B8EA425CA2383340A9FA961F0AB40F06645B3CF`. Los APK y las evidencias permanecen fuera de Git. No se habilitó TalkBack ni se modificaron ajustes del Samsung.

**Cierre del laboratorio.** Se retiró el túnel del AVD y se verificó que quedaban cero redirecciones. Se detuvieron la API, los adaptadores, el emulador y PostgreSQL. Se comprobó que los puertos del laboratorio quedaron libres. Se retiraron el AVD Yuku_R8 y los cinco archivos de credenciales sintéticas. La revisión automática bloqueó por política el borrado recursivo de la carpeta de trabajo. `dotnet clean` completó las 15 limpiezas de compilación. Quedaron unos 1047 MiB en `D:\Yuku-M11-R8`, incluidos los restos de compilación y la base local sintética detenida. El expediente está fuera de esa carpeta.

## R7 · Corrección de S08 en MAUI 10

Cambio limitado al encuadre inicial del mapa Free en Android. Se conservan el APK 164 y su evidencia independiente en R6. El titular confirmó la nueva ronda en el Samsung.

| ID | Flujo y condición | Implementación | Verificación automática | Verificación nativa |
|---|---|---|---|---|
| R7-01 · S08 | Al abrir Tokio u Osaka, dejar sitio entre la cabecera y el pin más al norte, en ES/EN al 100 % y al 150 %. | FreeMapPage y FreeMapViewport. | Cuatro fallos reproducidos y resueltos. | Pasa en 165. Separación visible en ambos idiomas y escalas. Ver R7-04. |
| R7-02 · S01/S02 | Mantener el radio actual cuando alcanza, sin cambiar selección, zoom manual ni la cámara al cerrar la ficha. Admitir ciudad vacía y espacio insuficiente. | Solo al encuadrar otra ciudad. | Seis límites y regresión de mapa en verde. | Pasan ciudades disponibles, toques, fichas, zoom y regreso. Sin ciudad vacía en Render. |

### R7-03 · Verificación local y reproducción de 165

El [mapa Free](../../src/TravelCompanion.Mobile/Pages/FreeMapPage.xaml.cs) espera la medición inicial de la cabecera cuando la caché llega antes del diseño. Al cambiar de ciudad sin selección usa el [espacio vertical disponible](../../src/TravelCompanion.Mobile/Platforms/Android/FreeMapViewport.cs), el centro existente y la distancia al marcador más septentrional. Reserva los 48 dp del icono y 8 dp de margen. Si no queda sitio para separar los grupos o ya caben, conserva el radio previo. El ajuste no interviene en la ficha ni en los gestos del usuario.

Sobre la misma base de R5, con SDK 10.0.401 y los mismos 136 paquetes, se repitieron sus comandos de restauración, compilación y pruebas con `$out = "$root/r7"`, `ApplicationVersion=165` y filtro `FullyQualifiedName~FreeMapViewModelTests|FullyQualifiedName~FreeMapStoreTests`. Antes de ajustar el radio se reprodujeron cuatro fallos de geometría con nueve casos. Se añadió el caso de espacio residual de 1 dp. Después pasaron los diez casos dentro de las 41 pruebas de mapa. Release para Android terminó con 0 errores y 210 advertencias XC0025. Pasaron 1079/1079 de Mobile y 122/122 de Shared, sin omisiones. Los totales no se suman a las pruebas enfocadas.

Se comprobó la firma v1/v2/v3 con el mismo certificado y el paquete de beta 1.0, mínimo 23 y destino 36. Sin tráfico en claro, sin receptores propios de alarma y arranque, sin modo depurable. En arm64-v8a y x86_64 se verificaron 106 bibliotecas AOT por arquitectura y la DLL móvil recortada con SHA-256 `A83B758FE190199E4F373C3A7E6041CCDF572BDA0A2D74F809543CEB4E7544B5`, origen de beta sin el principal, encuadre, escala y control de permisos. Se verificaron los tres parches en reversa y se reconstruyeron desde Git en memoria los 17 archivos cambiados. Coincidieron 385/385 insumos y 120/120 archivos de los proyectos de prueba y auxiliares.

| Archivo local bajo `artifacts/beta06/physical/m11-00/r7` | SHA-256 |
|---|---|
| `TravelCompanion-beta-165.apk` | `081BCA644CE345F5911CCCE02E8D64F1D2FD5A2C6CA60C8648934D515E417984` |
| `mobile-165.patch` | `4C2D482DFB5357E087E616C8F7DB9F54EDE20317617F1CAE7FFADFBA79A8DC29` |
| `new-map-165.patch` | `1C13E4C4EF1EFE4DB28B6355A7A6B5624B3C655B4BE14DF152A24FE70B677389` |
| `new-test-165.patch` | `3F51C54D3C776C1C5B64FD41051DB6BD14842E3AD612239C4D80CEAED1038573` |
| `eol-165.json` | `16B446D72EC1FC92BC997267B1E1AF2E3CDC2E6AFC3F0911DAC9E1531EA543A8` |
| `candidate-after.sha256` | `E60D9A156E848E23B7557B2711443E7AF05576F7DB132AB444064676FDF146CF` |
| `tests-after.sha256` | `22C7EC5692F718CE90302E711E3E3234EEDF119F5164AA3D9094FD40528BD85B` |
| `focused.trx` | `1337258CE2040B8BE0981A595D4DFE0ECBBC6A41B86BA574304528F35B520729` |
| `mobile-final.trx` | `BBA693D363E2B93262010E3112E91B5EABCF317118BF247F546E8365A4144A4D` |
| `shared-final.trx` | `E4F81E6307AE7BF8A437C899BA0912BB0B496CE9BC4EE1BA1E09D389417A1680` |

### R7-04 · A02, MAP-01/02 y S08 en el Samsung

19 de diciembre de 2026, 20:17–20:27 CET. Se comprobó el acceso sin una operación activa, el hash de la instalación 164 y el estado original de R6-01. Alimentación USB, 95 % y 27,8 °C. Tras `adb -d install -r` se verificaron código 165 y la misma huella que el APK de R7-03 en el archivo instalado. La API de beta conservó el SHA de R6, salud y disponibilidad en 200 y base disponible. La lectura de Free confirmó los mismos recuentos en las tres ciudades. Se mantuvo la instalación existente y su viaje anónimo.

**MAP-01 pasa.** Se abrió el marcador azul de Ueno o Kawaramachi, se cerró la ficha y se tocó directamente un marcador rojo del grupo ya centrado. En los 16 toques comprobados hubo cartografía visible, cambio a dorado, símbolo y ficha concordantes. Los restringidos ocultaron el nombre y la descripción. No se usaron categorías para sustituir los toques. Se vio la acción de 30 minutos y no apareció una solicitud de ubicación.

| Cruce | Tokio · libre y restringido | Kioto · libre y restringido | Osaka · libres y con pase | Filas azules del pin de Ueno en 164 → 165 |
|---|---|---|---|---|
| ES 100 % | 35 y 58 de 66 | 12 y 20 de 65 | 0 y 65 | 129 → 129 |
| ES 150 % | 35 y 58 de 66 | 12 y 24 de 65 | 0 y 65 | 27 → 130 |
| EN 100 % | 35 y 58 de 66 | 12 y 24 de 65 | 0 y 65 | 129 → 129 |
| EN 150 % | 35 y 58 de 66 | 12 y 24 de 65 | 0 y 65 | 27 → 130 |

Se usó el criterio de color de R6-08 ampliando el rectángulo a x = 741–888 e y = 510–950 para ambos APK por el cambio de posición. Al 150 % el azul visible en 165 abarcó y = 767–896, separado de la cabecera. La tilde de Ueno y los candados del norte de Osaka se ven íntegros al abrir. Al tocar el grupo de Osaka en ES 150 % se abrió la ficha restringida 65 de 65. En la primera apertura, al volver a Tokio y al entrar de nuevo se conservó el encuadre. No se eliminó la caché.

**MAP-02 en las ciudades disponibles.** Funcionaron el cierre con Atrás, el zoom manual en ambas direcciones, el cambio de ciudad, la prioridad de la opción gratuita al tocar la zona solapada, las flechas 20 → 21 → 20 y cinco salidas en un proceso. La primera incluyó Atrás y reapertura, la quinta doble toque sin red. Se verificó la continuidad del proceso al entrar y salir, el acceso sin sesión privada y el restablecimiento de red. En EN al 150 % Tokio cargó desde caché al cortar la red. En una nueva sesión ES, al pasar a Osaka sin conexión se mostró Reintentar. Tras recuperar la red esa acción devolvió el mapa con los 65 marcadores. Las pruebas de [ciudad vacía y recuperación](../../tests/TravelCompanion.Mobile.Tests/FreeMapViewModelTests.cs) ejercitan la lógica en ambos idiomas. Falta ver la ciudad vacía en pantalla de laboratorio.

**Intentos descartados.** Un toque sobre el grupo superpuesto eligió el pin libre prioritario (`es100-overlap`). Se probó el candado por separado tras centrar el grupo. Durante otra entrada se intentó interactuar mientras cargaba el mapa y se terminó en la pestaña del pase (`es100-hot-t`, `early-*`). Se volvió a Mapa, se esperó la carga y se repitió la secuencia. Al ampliar el texto una coordenada de acceso anterior quedó fuera del botón y se corrigió el punto de toque. Ninguno de estos intentos sustituye una selección de la tabla.

### R7-05 · A01, REL-04 y cierre de la prueba física en 165

En V7 se volvió a probar la edición de D3 a las 19:00. El título de la única cena recibió el sufijo temporal de R6-05. Un guardado llevó la revisión **12 → 13**. Se cerró sesión, se ingresó de nuevo con PIN y se vio el cambio una sola vez. Se retiró el sufijo y se guardó una vez, **13 → 14**. Mismos tres ID, hotel y huellas inicial, temporal y final de R6-09. Ver `v7-cena`, `v7-saved`, `v7-relogin` y `v7-restored`.

El contraste HTTPS final de los tres viajes confirmó las fechas, bases y huellas originales de R6-09. Revisiones finales V7 = 14, V14 = 12 y V21 = 13. Cada cierre de las sesiones auxiliares dio 204 y la siguiente lectura 401. El Samsung quedó en acceso sin PIN escrito, con el 165 confirmado por hash, escala del sistema 1,0, densidad 600, modo nocturno activo, rotación automática, orientación 0 e idiomas del paquete `[]`. Ubicación y notificaciones denegadas, red permitida, cadena de prueba desactivada y cero túneles. No se activó TalkBack ni se usó biometría.

El manifiesto local `r7/physical/series-165.sha256` incluye 81 capturas, con SHA-256 `90376C6B79E505334843F7CD3532865239069BE7A640D0D45EBC7C80522EFE77`. Los prefijos y sufijos de los mapas siguen la convención de R6-02. Se descartaron dos capturas con una notificación ajena y se cubrió la franja superior en las siguientes. No se publicó la evidencia.

**Control de cierre de R7.** Se cotejaron los manifiestos de las 131 capturas de R6 y las 81 de R7 con sus ficheros, los parches, los 81 enlaces locales, las huellas de las pruebas, el APK y los 36 controles de la matriz. Pasaron `git diff --check -- src tests docs/plans/maui-net11-validacion.md` y la comprobación inversa de los parches. Los cambios siguen locales, sin commit ni despliegue. Para reproducirlos hay que incluir también los archivos nuevos de encuadre y pruebas de escala.

## R6 · Samsung con el APK 164

19 de diciembre de 2026, hora de Madrid. Evidencia local bajo `artifacts/beta06/physical/m11-00/r6`.

### R6-01 · Instalación, sesión y entorno

El titular desbloqueó el Samsung SM-S948B, Android 17, parche del 5 de octubre de 2026. Red por HTTPS, sin túneles ADB, carga USB al 92 %, temperatura informada de 27,1 °C. Pantalla vertical de 1440 × 3120, 600 dpi, rotación automática, modo nocturno activo, escala 1, es-ES y lista de idiomas de la beta inicialmente vacía. Ubicación precisa, aproximada y notificaciones denegadas. No se activó TalkBack ni se usó biometría.

Se abrió expresamente `com.yuku.travelcompanion.beta`. La pantalla del viaje Free no mostraba operaciones en curso ni el contador de pendientes de Asistente. La raíz de acceso gratuito y su itinerario de tres días ya existían en el dispositivo. Para preservarlos se instaló con `adb -d install -r` desde 162, sin borrar datos. El sistema devolvió `Success`. `dumpsys package` indicó código 164 y `sha256sum` sobre el archivo de `pm path` confirmó `CC837DD8AE48B6E2CF29B7944B67E318D9F52BF1194E66247DDADD55780A5C4E`, idéntico al binario de R5. La misma agenda reapareció. En este estado, «Crear mi viaje» abre la agenda existente y el mapa se alcanza desde la pestaña Mapa. No se probó una primera instalación en blanco.

### R6-02 · A02, S01 y MAP-01

**Pasa en 164.** En cada cruce se tocaron directamente un pin gratuito y uno restringido en cada ciudad. La cartografía era visible, los pines azules con tilde tenían prioridad en las agrupaciones y los rojos mostraban candado. El único seleccionado pasó a dorado y conservó su símbolo por encima de la ficha. Las dos fichas abiertas por ciudad fueron coherentes con el acceso. Las restringidas ocultaron nombre y detalle. No se concedió ubicación.

| Idioma y escala de la app | Tokio · gratuito y restringido | Kioto · gratuito y restringido | Osaka · libres y con pase | Prefijo local |
|---|---|---|---|---|
| ES 100 % | 13 y 33 de 66 | 12 y 33 de 65 | 0 y 65 | `es100` |
| ES 150 % | 13 y 30 de 66 | 12 y 30 de 65 | 0 y 65 | `es150` |
| EN 100 % | 13 y 33 de 66 | 12 y 33 de 65 | 0 y 65 | `en100` |
| EN 150 % | 13 y 22 de 66 | 12 y 30 de 65 | 0 y 65 | `en150` |

Las capturas terminan en `-t-free`, `-t-locked`, `-k-free`, `-k-locked` y `-osaka`. Se excluyeron las barras de sistema. El manifiesto de esta primera serie, `r6/free.sha256`, recoge 51 capturas y tiene SHA-256 `D344080581CF2BD6EB99D7BA506E689F3D71BF9B3ACE0E6EC0A2738BB7F7A733`. El detalle del catálogo sintético conserva algunos sustantivos en español en la interfaz inglesa.

**R5-01 y S08.** En acceso se activó «Beta · Probar texto al 150 %». En ES la altura de la descripción de dos líneas pasó de 167 px a 253 px y la indicación del acceso gratuito de 57 a 84 px. La escala global consultada en Android siguió en 1,0. Se volvió al tamaño del sistema con el botón de la beta. En EN se activó otra vez el 150 %, se salió al acceso y se confirmó que reiniciar el proceso restablece la escala normal. La ficha restringida en ES al 150 % permite desplazar las acciones hasta «Más opciones». En Tokio al 150 % el panel superior tapa parte del grupo superior al abrir. El pin probado en la agrupación central y todas las selecciones quedaron visibles. Ver ampliación en R6-08.

### R6-03 · S02 y MAP-02

Se verificaron flechas 33 → 34 → 33, cierre, retorno a los estilos originales, cambio de ciudad y regreso a Tokio, acción de 30 minutos y cinco salidas por PIN, incluidas dos con doble toque. Tras una salida en inglés sin red se usó Atrás y se reabrió. Se mantuvo la pantalla de acceso. La primera serie incluyó un reinicio explícito. En una segunda serie en ES al 100 % se hicieron cinco ciclos de acceso Free → Mapa → Cambiar PIN en el mismo proceso. El PID coincidió antes y después de cada salida. Tras el primer ciclo se repitieron Atrás y reapertura, y en el quinto se hizo doble toque sin red. Las cinco veces se volvió al acceso, sin recuperar un viaje privado. Evidencia en las parejas `cycle-1-map` y `cycle-1-login` hasta `cycle-5`. El caso de ciudad sin marcadores tiene evidencia de lógica en R5. Osaka representa cero gratuitos con oferta de pago.

Tras comprobar los 682 paquetes permitidos, el UID exclusivo y la cadena de prueba desactivada, se bloqueó temporalmente solo la beta mediante el mecanismo descrito en S05. En inglés al 150 % Kioto estaba disponible al cortar. En la nueva sesión al 100 %, al pasar de Tokio a Osaka apareció un error recuperable. Tras devolver la red al paquete, «Retry» repuso mapa y 65 pines restringidos (`en100-fifth-cut` y `en100-fifth-retry`). Se verificaron `enabled/deny` durante cada corte y `disabled/allow` después, sin cambiar la conectividad del teléfono. Se restauró el idioma del paquete a la lista vacía. El teléfono se bloqueó por inactividad al finalizar este tramo.

### R6-04 · Punto de partida para A01 y A03

Render mantuvo el SHA de API de R4 en el servicio de beta. Salud y disponibilidad devolvieron 200 con base disponible. Sesiones HTTPS independientes comprobaron viajes y titulares distintos, fechas, identificadores únicos y hoteles con dirección. V7 tenía revisión 10 y 3 actividades con una sola cena de D3 a las 19:00. V14 tenía revisión 12 y 59 actividades. V21 tenía revisión 11 y 86 actividades. Las tres sesiones cerraron con 204 y la lectura posterior con cada token devolvió 401. Se conservaron huellas abreviadas de los conjuntos de actividades para comparar tras las pruebas.

### R6-05 · A01, REL-04 y S03 en V7

**A01 pasa en 164.** Tras cerrar V14 se abrió V7 por PIN. D1 mostró Sakura QA Centro A, Ueno Galería QA 09 y Visita QA V7. En D3, 12 de mayo a las 19:00, se añadió el sufijo de prueba ` QA` a una sola reserva, «Cena QA V7», y se pulsó Guardar cambios una vez. Otra sesión confirmó revisión 10 → 11 y tres actividades únicas. Se cerró sesión en el teléfono y se volvió a ingresar por PIN. Se vio una sola cena con el cambio. Al retirar el sufijo y guardar una vez la revisión pasó a 12 y se recuperó el título original. Evidencia en `v7-confirm`, `v7-relogin` y `v7-restore-check`. Cotejo final en R6-09.

**S03 parcial.** Planificar abarcó del 10 al 16 de mayo de 2027, informó tres planes existentes y pasó de carga a 27 ideas. Al cambiar Sakura QA por Marunouchi Galería QA 11, la tarjeta de Marunouchi Ramen QA 04 siguió indicando cercanía a Sakura QA. Se reprodujo el problema de la explicación señalado en R5. Se descartó la propuesta y se conservó la única idea ya aceptada. Ver `v7-pending`, `v7-27`, `v7-swap-note` y `v7-discard`. Falta crear y aceptar desde cero en otro viaje, sin agregar ideas al de referencia.

### R6-06 · S04 y R3 en V14

**S04 parcial.** D1 mostró Sakura QA. En el cruce D7/D8 figuró Kamo QA en Kioto. En D10 figuró Namba QA y se vieron las visitas de Kioto, entre ellas Gion por la mañana. Se abrió el menú del calendario sin importar ni exportar datos. Evidencia `en-v14-d1`, `en-v14-d7`, `en-v14-d8`, `en-v14-d10` y `en-v14-calendar`. Se conservó la revisión 12. No se repitieron el alta, los cambios de tren ni la aplicación de la segunda semana en este viaje existente.

**R3 pasa en ES y EN.** Al volver tras el bloqueo, la sesión que había quedado en inglés tenía «Borrar consulta» en español después de restituir el idioma del paquete. Se repitió desde acceso, en procesos nuevos, primero en inglés y después con el idioma del sistema en español. Se comprobó «Clear query» y «Borrar consulta» respectivamente. En ambos casos se escribió una consulta de 130 caracteres con teclado visible, se verificó el estado sin resultados y se midió el campo de (270, 389) a (1140, 569). El botón midió 180 × 180 px, equivalentes a 48 × 48 dp. Los toques en (1141, 390) y (1318, 567) borraron dos consultas distintas. Desapareció el botón y el campo recuperó su ancho. Al confirmar Gion apareció una sola coincidencia, Gion Galería QA 27 del 10 de junio de 2027. Se abrió la ficha con mapa y dirección en D10 y se volvió a la consulta y a D1. Evidencia `en164-gion`, `en164-d10`, `en164-d1` y equivalentes `es164`. Se distingue la prueba en procesos nuevos de la mezcla de idiomas durante la transición.

### R6-07 · V21, S05, INT-03 e INT-04

- **Copia local.** D1 mostró Sakura QA. Se actualizó la copia de las 16:21 a las 19:59. En el intento siguiente se cortó la red solo a la beta antes de iniciar la descarga. Apareció «Descarga incompleta. Se conserva la última copia disponible». Durante los cortes se consultaron D7 con Sakura QA, D8 y D14 con Kamo QA, D15 con Namba QA y D18, D20 y D21 con Ueno QA, incluso días sin abrir en esta ronda. D21 sobrevivió a segundo plano y reapertura sin red. Con red, reintentar en D20 mostró la copia de las 20:00. Ver `v21-offline-cut`, `v21-off7` a `v21-off21` para los días indicados, `v21-resume` y `v21-offline-retry`. El corte no acredita una interrupción a mitad de la transferencia.
- **Edición y reconciliación.** En D20, 20 de julio a las 19:00, se agregó el mismo sufijo temporal a «Cena fija V21». Guardar sin red mostró error y mantuvo la edición en pantalla. El servidor seguía en revisión 11. Con conexión, un único reintento manual llevó la revisión a 12, con una sola cena modificada. Se restituyó el título en revisión 13. Ver `v21-offline-edit`, `v21-offline-unsaved`, `v21-edited` y `v21-restored`. Una captura posterior, `v21-offline-final`, solo muestra una descarga en curso. La verificación de la revisión 13 es del servidor.
- **Alcance.** Se comprobó la recuperación de la copia y el reintento de la edición. No se volvió a crear el viaje ni a generar las tres semanas. La prueba de pérdida del acuse tras la confirmación corresponde a S07 en laboratorio, separada del corte previo al envío en el Samsung.

### R6-08 · S06 y S08 en el Samsung

Al pasar entre Free, V14, V7 y V21 se cerró cada sesión y se comprobó la agenda de destino. No se observaron datos del titular anterior en las pantallas revisadas. No se dispuso de perfiles para los casos de acceso vencido, revocado, de solo lectura y dos viajes del mismo titular. Falta provocar una respuesta tardía en el dispositivo.

En V7 al 150 % se vio un error recuperable con la agenda disponible y «Tokyo» en la cabecera. Al tocar Reintentar reaparecieron Sakura QA Centro A y Planificar. Se abrió el planificador de siete días y se volvió a la agenda. Ver `v7-150`, `v7-150-retry`, `v7-planning-150` y `v7-150-back`. No se atribuye el fallo inicial a la escala sin aislar la causa.

**Solapamiento reproducido.** En la vista inicial de Tokio, el marcador azul al norte de la agrupación central aparece debajo del panel a escala 150 % en ambos idiomas. En los recortes de 1440 × 2791 px de `es100-t`, `es150-t`, `en100-t` y `en150-t`, dentro de x = 766–889 e y = 510–754 se detectó azul (R < 30, 63 < G < 142 y B > 164) en 129 filas a escala normal frente a 27 al ampliar. El toque en (824, 775) de la pantalla completa abrió Ueno Galería QA 01, 35 de 66, con pin dorado visible. Al cerrar quedó centrado en azul. En Osaka, el toque en (612, 853) abrió la ficha restringida 41 de 65. Ver `ueno-pre`, `ueno-center`, `ueno-closed`, `north-osaka` y `north-osaka-tap`. El problema es la visibilidad inicial del símbolo. Las selecciones probadas funcionaron. R7-04 verifica la corrección del encuadre en 165. Resta completar la cobertura táctil. Sin pruebas de lector de pantalla.

### R6-09 · Contraste final y devolución del equipo

Al cierre se verificó de nuevo el SHA `9b4849baf6b65674b5adb9f5c6e6b35d1c097d24` de la API de beta y HTTP 200 en salud y disponibilidad, con base correcta en `/health/ready`. Tres sesiones HTTPS independientes cotejaron titular, viaje, fechas, revisiones de configuración y agenda, hoteles y direcciones. Cada cierre devolvió 204 y la lectura posterior con ese token, 401. Se compararon los primeros 20 caracteres de SHA-256 de los ID únicos ordenados, los segmentos de alojamiento y las filas de ID, título, fecha y hora ordenadas por ID. Los conjuntos iniciales y finales coinciden. Las revisiones de V7 y V21 aumentaron al editar y restituir.

| Viaje | Revisión | Actividades únicas y huella | Bases y huella | Agenda inicial y final | Agenda durante la edición |
|---|---|---|---|---|---|
| V7 | 10 → 11 → 12 | 3 · `9B6F4AF6855AE0B5182D` | 1 · `240A7A2CBD7F4B53C77C` | `0255A5FF3085DD425D77` | `7243E35CD01B60F92256` |
| V14 | 12 | 59 · `16EE20952618F6FB3F73` | 3 · `CEEC80E25B7F38375185` | `E2835FBF9D81211856C4` | Sin edición |
| V21 | 11 → 12 → 13 | 86 · `47F2204BE0F2C81FF708` | 4 · `801411C536AE53490C85` | `81F23E555483A128C9AD` | `6D3AF0A3EAA582039BF0` |

La sesión del teléfono se cerró en Cuenta. Se recuperó el texto normal mediante el botón de la beta. Acceso en español, sin PIN escrito (`es164-final`). Se verificaron versión 164, idiomas del paquete `[]`, escala global 1,0, densidad 600, modo nocturno activo, rotación automática y orientación 0. Ubicación y notificaciones continuaron denegadas. Red de la beta permitida, cadena de prueba desactivada y cero túneles. No se borraron los datos de la app.

El manifiesto local `r6/series-164.sha256` incluye 131 capturas de la beta tomadas entre las 19:42 y las 20:09 CET, incluidas las 51 de la primera serie. SHA-256 `09AC71243E73C3C393BC65F199A884EA501D470F62720A804C5FE06A379F57CF`. Los nombres de evidencia de esta sección omiten la extensión `.png`.

## R5 · Candidato de MAUI 10 para la ronda física

19 de diciembre de 2026. Evidencia bajo `artifacts/beta06/physical/m11-00`. El dispositivo conectado figuró bloqueado en `dumpsys window policy`. Al terminar, el hash de `base.apk` seguía correspondiendo a 162, con densidad 600, escala 1 y lista de idiomas vacía para la app. Sin interacción de pantalla, cambios de ajustes, biometría ni TalkBack.

| ID | Flujo y condición | Implementación | Verificación automática | Verificación nativa y bloqueo |
|---|---|---|---|---|
| R5-01 · A02/S01 | Alternar texto del sistema y 150 % solo en la beta HTTPS Android. | [Acceso](../../src/TravelCompanion.Mobile/Pages/LoginPage.xaml.cs) y [actividad Android](../../src/TravelCompanion.Mobile/Platforms/Android/MainActivity.cs). Selección en memoria, limitada al proceso. | Compiló en Release. Dos pruebas de textos ES/EN. MSBuild confirmó que solo la beta define `INTERNAL_BETA` entre los cuatro perfiles comprobados. | Verificado en R6 con ambos idiomas, botón de restauración y reinicio del proceso. |
| R5-02 · A02/S01–02/S08 | Mapa, fichas, selección y salida en los cuatro cruces de idioma y escala. | La opción de R5-01 permite preparar las combinaciones sin editar el sistema. | FreeMapViewModelTests 20/20 y FreeMapStoreTests 11/11, incluidos vacío, caché y reintento. | Se completaron los cuatro cruces en R6. Ver el alcance de S02 y S08. |
| R5-03 · A03/S06 | Bloquear generar, reemplazar y aplicar al perder la edición aunque sigan el mismo usuario y viaje. | Se comprueban contexto, permiso efectivo y opciones vigentes en el [planificador](../../src/TravelCompanion.Mobile/ViewModels/DayPlannerViewModel.cs). Se actualizan las dos páginas al recibir cambios de sesión. | Nueve cruces con PIN de edición, más pérdida de acceso sin pulsar, 401 sin cuerpo y reapertura de borrador. | Faltan perfiles con vencimiento, revocación y solo lectura en pantalla. |
| R5-04 · A03/S06–07 | Una respuesta tardía no habilita acciones ni actualiza otra sesión. | Verificaciones después de las esperas, también en [reemplazos y recuperación](../../src/TravelCompanion.Mobile/ViewModels/DayPlannerViewModel.Replacement.cs). | Se probaron tres éxitos tardíos, un 401 de una sesión anterior, opciones deshabilitadas tras 409 y reintento después de recuperar el permiso. | Pendiente en teléfono con datos aislados. |
| R5-05 · A01/A05 | Preservar 162 y asociar el siguiente candidato a fuentes, firma y API. | Conservados 162, 163 y 164. El 163 es intermedio y nunca se instaló. | Dos compilaciones Release. En 164 coinciden firma, origen, 384 insumos y 120 archivos de los proyectos de prueba y auxiliares incluidos. | Instalación y huella verificadas en R6. La escritura y el reingreso se evalúan aparte. |

### Qué cambió y cómo se verificó

- **Autorización.** En el cliente anterior, perder edición, pasar a solo lectura o vencer el acceso sin cambiar de viaje dejaba habilitadas las operaciones de una propuesta abierta. Los nueve intentos llegaron al manejador HTTP local. Tres respuestas de éxito simuladas también se publicaron después de la pérdida de acceso. La API real comprueba el permiso en [DayPlanService](../../src/TravelCompanion.Api/Services/DayPlanService.cs). No se demostró una escritura no autorizada en el servidor.
- **Primer ciclo.** En `r5/planner-before.trx` fallaron los 12 casos nuevos y pasaron los 70 anteriores. Tras la corrección pasaron 85/85 pruebas enfocadas, 1064/1064 móviles y 122/122 compartidas. El APK 163 se descartó al detectar los casos siguientes.
- **Segundo ciclo.** En `r5b/second-before.trx` fallaron 3/89. Se reproducían el permiso recuperado desde opciones guardadas sin actualización válida, un segundo envío tras un 401 sin cuerpo y el reemplazo de una tarjeta tras un conflicto aunque las nuevas opciones negaban edición. Ahora la caché permite reconstruir la vista y solo las opciones actualizadas habilitan las operaciones. Un 401 vence únicamente el contexto que lo originó. Se mantiene la distinción con límites de cuota y compra. Pasaron 89/89 tras corregirlo.
- **Referencia final.** Se añadió una prueba con PIN pago que pierde el acuse, pasa a solo lectura, reabre el borrador y recupera la edición. Se confirmó el mismo identificador de mutación, la misma selección y una confirmación local de revisión 6. El control de unicidad en base corresponde al laboratorio PostgreSQL de R4. En 164 pasaron 90/90 enfocadas, incluidas en 1069/1069 de Mobile, y 122/122 de Shared, sin omisiones. Los 16 casos de búsqueda, 9 de acceso al catálogo, 8 del editor y 15 de cierre de sesión están incluidos en Mobile. La API no cambió y sus resultados se mantienen en R4.
- **Observación S03.** Las capturas 65–67 y 69 muestran que, al sustituir QA 11 por QA 09, se guardó QA 09 pero la explicación de cercanía de la tarjeta siguiente continuó mencionando QA 11. El texto se genera en [DayPlanning](../../src/TravelCompanion.Api/Services/TravelChatService.DayPlanning.cs) y [la prueba del reemplazo](../../tests/TravelCompanion.Api.Tests/DayPlanReplacementTests.cs) preserva las demás tarjetas. Queda para una revisión de la API. Cambiar nombres en la frase desde el teléfono no permitiría asegurar la distancia correcta.

### Evidencia del APK 164 y reproducción

Base `2d0ac8c4df33531e53d72be65dd4b6c4c177beb6` con cambios locales, SDK 10.0.401 y Android Build Tools 36.0.0. Para 163 se usó `r5` y para 164 `r5b`. Ambos builds terminaron con código 0, cero errores y 210 advertencias XC0025. Se conservó la misma carpeta de compilación Android de R5, con restauración y recompilación sin incremento. Las 136 entradas resueltas del grafo coinciden con 162. `dotnet msbuild -getProperty:DefineConstants,ApplicationId` comprobó la exclusión del control de escala en Android normal, Android de revisión e iOS. Solo se compiló para Android beta.

```powershell
$root = 'artifacts/beta06/physical/m11-00'
$out = "$root/r5b"
$android = "$root/r5/android"
$mobile = 'src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj'
$common = @('-p:NuGetAudit=false', "-p:RestoreSources=$HOME/.nuget/packages", '--verbosity', 'minimal', '--disable-build-servers', '-m:1')
$beta = @('-p:TravelCompanionBeta=true', '-p:TravelCompanionBetaApiBaseUrl=https://travelcompanion-beta.onrender.com', '-p:AndroidPackageFormats=apk', '-p:ApplicationVersion=164')
dotnet restore $mobile -p:TargetFramework=net10.0-android -p:Configuration=Release --artifacts-path $android @common @beta
dotnet restore src/TravelCompanion.Shared/TravelCompanion.Shared.csproj --artifacts-path $android @common
dotnet build $mobile -c Release -f net10.0-android --no-restore --no-incremental --artifacts-path $android @common @beta
$tests = 'tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj'
$filter = 'FullyQualifiedName~DayPlannerViewModelTests|FullyQualifiedName~BetaTextPreviewTests'
dotnet test $tests -c Release --artifacts-path "$out/logic" @common --logger 'trx;LogFileName=focused.trx' --results-directory $out --filter $filter
dotnet test $tests -c Release --artifacts-path "$out/logic" @common --logger 'trx;LogFileName=mobile-final.trx' --results-directory $out
dotnet test tests/TravelCompanion.Shared.Tests/TravelCompanion.Shared.Tests.csproj -c Release --artifacts-path "$out/logic" @common --logger 'trx;LogFileName=shared-final.trx' --results-directory $out
```

`apksigner verify --verbose --print-certs` validó v1/v2/v3 con el certificado de 162. `aapt dump badging` y `aapt dump xmltree` confirmaron `com.yuku.travelcompanion.beta`, versión 1.0, mínimo 23 y destino 36, tráfico en claro desactivado y ausencia de los dos receptores propios. En arm64-v8a y x86_64 se contaron 106 bibliotecas AOT por arquitectura. Se leyó la DLL móvil de ambos `libassembly-store.so` en memoria con LZ4 del SDK. Coincidieron con el ensamblado recortado y con SHA-256 `53E16848BE1A462984D4BACB826D600F3FD3742B315D619AC3391105779A3198`. En ambos constan el control de texto y la comprobación de permisos. Se verificó el origen `https://travelcompanion-beta.onrender.com` y la ausencia del origen principal. La comunicación real del 164 se confirmó después en R6.

Los manifiestos previos y posteriores coinciden. Se verificaron los dos parches en reversa con `git apply --reverse --check`. Por separado se leyeron los blobs de la base con `git cat-file --batch`, se aplicaron en memoria los 12 cambios, se contrastaron los hashes de los blobs y se reprodujeron los finales de línea de `eol-164.json`. Coinciden los 384/384 archivos de entrada y los 120/120 del manifiesto de pruebas. Los parches y el APK están en la máquina local. La CI de la base no incluye estos cambios.

| Artefacto | SHA-256 |
|---|---|
| `r5/TravelCompanion-beta-163.apk` | `A7DFEAD910C3E2F8F1369EA33C2C9293F9E56F8537AA43A365BBDEE540083B0C` |
| `r5b/TravelCompanion-beta-164.apk` | `CC837DD8AE48B6E2CF29B7944B67E318D9F52BF1194E66247DDADD55780A5C4E` |
| `r5b/mobile-164.patch` | `5B9A8537FE82573E0A71910E4CF007B3CBF01042F581B1A9B1E041714380D59F` |
| `r5b/new-test-164.patch` | `3F51C54D3C776C1C5B64FD41051DB6BD14842E3AD612239C4D80CEAED1038573` |
| `r5b/eol-164.json` | `FFA4213FE1134B1310B310E258187288E8A77103CE1F7CF07FDB3FBE7B7BAA4F` |
| `r5b/candidate-after.sha256` | `51642F690708FF6E80572365F14C1AB81A3893EBB52C68C33CEFCFCB8BC6F44F` |
| `r5b/tests-after.sha256` | `10A9CBBBFBB193CBCFFAE49EFB48147BFD7F2552B14BBDDE6AC719B2B535A16C` |
| `r5b/focused.trx` | `F189FB49F12468E09B70056F654E50B4690854BDC171B0AB395C72938D46335A` |
| `r5b/mobile-final.trx` | `FD73A44A4F7D9D52C07CBC668582E9254C2903C82631788EAA9B45CAEC68F7E9` |
| `r5b/shared-final.trx` | `405D10D62674BE0C563BDCE75756CB2F8A0E4D7C91800979822D84CA0ABA9659` |

### Guion físico de R5 ejecutado en R6

Con el Samsung desbloqueado por el titular, comprobar primero que la beta está en acceso sin escrituras pendientes. Instalar el 164 y verificar su huella. En acceso, sin PIN escrito y sin operación en curso, usar «Beta · Probar texto al 150 %». Comparar la altura del mismo texto autoescalable y su disposición antes y después, con la misma densidad. Verificar que se mantiene al entrar en Free, alternar por separado ES y EN en el paquete y repetir las fichas y los toques reales de S01–S02. Restaurar con «Beta · Volver al tamaño del sistema» y verificar también el reinicio del proceso. Comprobar el estado de la sesión tras cada recreación y repetir R3 en los dos idiomas. Conservar los ajustes originales.

## R4 · Revalidación del 19 de diciembre, sesión de las 19:13 CET

**Decisión provisional.** Mantener 162 como candidato de prueba. A01 conserva las escrituras verificadas hasta 160. Para 162 se confirmó la instalación y se releyeron los datos por API. El Samsung estaba bloqueado. No se repitieron interacciones, instalaciones ni escrituras desde el teléfono. A02, A03 y A05 siguen parciales. A04 sigue diferida por el titular. No se modificaron la API, los viajes, el SDK ni los ajustes del dispositivo.

### Identidad del candidato y del entorno

- **A01, A05.** Samsung SM-S948B, paquete `com.yuku.travelcompanion.beta`, versión 1.0 (162). Se cotejó `adb -d shell pm path` y `sha256sum` de la instalación con `r3b/TravelCompanion-beta-162.apk`. SHA-256 `719EAD38D9F3B3F1D6E099C021238B1255A6BB300F620DF15184FF82C032FAA8`. `apksigner verify --verbose --print-certs` validó v1/v2/v3 con el certificado de 155. `aapt` confirmó destino 36, arm64-v8a y x86_64. Se verificaron 106 bibliotecas AOT arm64 y la ausencia de los dos receptores propios.
- La DLL móvil en los dos almacenes de ensamblados tiene SHA-256 `9ECD254D9395BC8ED6C9234DAC7C727A590F9B2EBCB1E5AF10D653190B03BC86`. El atributo `TravelCompanionApiBaseUrl` apunta a `https://travelcompanion-beta.onrender.com`. Es una verificación estática. Se comprobó por separado con Render el despliegue activo de TravelCompanion Beta en `9b4849baf6b65674b5adb9f5c6e6b35d1c097d24`. `GET /health` devolvió 200 y `ok`. `GET /health/ready` devolvió 200, `ready` y base `ok`.
- Se reconstruyeron desde ese SHA los 14 cambios de `r3b/mobile-162.patch` con los finales de línea de `r3b/eol-162.json`. Coinciden los 384/384 insumos y los cuatro archivos de pruebas con los manifiestos preservados. La evidencia corresponde a las fuentes reconstruidas. En R4 se conservó el binario original.
- En `main` a `2d0ac8c4df33531e53d72be65dd4b6c4c177beb6` coinciden 379/384 insumos y 4/4 archivos de pruebas al normalizar los finales de línea. Las diferencias del perfil posterior de TestFlight están en `MauiProgram.cs`, `Pages/ScheduleItemDetailPage.xaml.cs`, `Services/ApiEndpointResolver.cs`, `Services/StorePurchaseService.cs` y `TravelCompanion.Mobile.csproj`. La API, Shared, Worker y Dockerfile coinciden entre ambos commits. Los manifiestos de entrega tienen el mismo SQL y distintas DLL de API. La [CI de main](https://github.com/JuanBZ92/TravelCompanion/actions/runs/50507577229) pasó en cinco trabajos. API registró 788 aprobadas y una omisión por falta de la exportación privada de noviembre. Mobile registró 1049 aprobadas y Shared 122. La CI de main no certifica el APK 162.

### Lecturas HTTPS con sesiones sintéticas nuevas

Se usaron sesiones independientes mediante `POST /api/auth/pin-login`. Para Free se comprobó el modo de vista previa y se consultaron `GET /api/mobile/free-map/cities` y los tres mapas. Para cada viaje se verificaron los permisos de edición y mapa completo, el titular y el viaje distinto, la correspondencia con `GET /api/mobile/builder/setup` y `GET /api/me/schedule`, fechas, hoteles con dirección, revisión y cantidad de identificadores únicos. Se preservaron los viajes existentes. No se ejecutó el script de escritura de Control.

| Criterio | Resultado observado | Qué falta |
|---|---|---|
| A02 · S01–S02 | Tokio 2/66 abiertos, Kioto 2/65 y Osaka 0/65. Todos los bloqueados ocultaron la recomendación. | Comprobación visual y táctil en el candidato. 162 carece de escala interna del 150 % para ES y EN. |
| A03 · S03 | V7, 10–16 de mayo de 2027, una base, revisión 10 y 3 actividades únicas. | Alta completa con estado nuevo. |
| A03 · S04 | V14, 1–14 de junio de 2027, tres bases, revisión 12 y 59 actividades únicas. | Alta nueva y oferta vacía en el entorno correspondiente. |
| A03 · S05 | V21, 1–21 de julio de 2027, cuatro bases, revisión 11 y 86 actividades únicas. | Alta nueva, corte, reanudación y reconciliación en el candidato. |
| A03 · S06 | Las cuatro llamadas a `POST /api/auth/logout` devolvieron 204. Cada token recibió 401 al volver a leer la agenda. | Sesión vencida, revocada, solo lectura, respuesta tardía y dos viajes del mismo titular en pantalla. |
| A03 · S07 | Pasaron las pruebas de PostgreSQL indicadas abajo. | Conservar el alcance de laboratorio. No se indujeron fallos en Render. |
| A03 · S08 | `dumpsys window policy` confirmó el bloqueo. Densidad 600, escala 1, sin idioma explícito para el paquete. | Desbloqueo manual para repetir R3 en inglés y controles de accesibilidad y diseño. TalkBack excluido. |
| A04 | Se conservó la ficha de observación. | Coordinar una persona externa y un V7 nuevo sin ayuda de navegación. |
| A05 | Se verificaron firma, fuentes y entorno. | Repetir los controles físicos pendientes, resolver las omisiones y revisar el expediente antes de aprobar. |

### Laboratorio independiente en main

SDK 10.0.401, Release, paquetes de caché local, directorio nuevo `artifacts/beta06/physical/m11-00/r4`. Sin cambios en `src` o `tests`. Para los casos de persistencia se inicializó PostgreSQL 17 temporal en loopback, puerto dinámico y autenticación SCRAM. Se detuvo con `pg_ctl -m fast -w stop` y se confirmó el apagado. El directorio temporal `m11r4_2d0ac8c_pg` quedó en disco al bloquearse la eliminación automática.

```powershell
$out = Join-Path (Get-Location) 'artifacts/beta06/physical/m11-00/r4'
$common = @('-c','Release','--artifacts-path',"$out/logic",'-p:NuGetAudit=false',
    "-p:RestoreSources=$HOME/.nuget/packages",'--verbosity','minimal',
    '--disable-build-servers','--results-directory',$out)
dotnet test tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj @common --logger 'trx;LogFileName=Mobile.trx'
dotnet test tests/TravelCompanion.Shared.Tests/TravelCompanion.Shared.Tests.csproj @common --logger 'trx;LogFileName=Shared.trx'
# TRAVELCOMPANION_TEST_POSTGRES apunta solo al clúster temporal de esta ejecución.
$filter = 'FullyQualifiedName~FreeBuilderTrialTests.Beta_journey_|FullyQualifiedName~FreeBuilderTrialTests.Beta_manual_write_|FullyQualifiedName~FreeBuilderTrialTests.Beta_v14_train_|FullyQualifiedName~FreeBuilderTrialTests.Beta_account_switch_|FullyQualifiedName~FreeBuilderTrialTests.Mixed_account_|FullyQualifiedName~YukuTripEndpointTests.Premium_session_reads_its_own_updated_schedule_but_cannot_edit_it|FullyQualifiedName~FreeBuilderTrialTests.Postgres_beta_|FullyQualifiedName~PostgresItineraryIdempotencyTests.Cancellation_while_waiting|FullyQualifiedName~PostgresItineraryIdempotencyTests.Permission_revoked_while_waiting'
dotnet test tests/TravelCompanion.Api.Tests/TravelCompanion.Api.Tests.csproj @common --logger 'trx;LogFileName=Api.trx' --filter $filter
```

| Evidencia local | Aprobadas / seleccionadas | SHA-256 |
|---|---:|---|
| `r4/Mobile.trx` | 1049/1049 | `6436124FB3121675BB82B676D6C72480D38D4A99E64FC692B25235597EAD1153` |
| `r4/Shared.trx` | 122/122 | `72DA84E3A08746866657F3992F4DD6752B1C9459F14E948CA46AADF26BD1A2E9` |
| `r4/Api.trx` | 24/24 | `732E7DEBEBADD26C382F61540B60F22ADF8001DFC2FFFC315611C003367934E3` |

Los tres comandos terminaron con código 0, sin fallos ni omisiones en la selección. Los cinco casos con PostgreSQL comprobaron doble envío, recuperación tras perder el acuse, conflicto de tren en V14, cancelación y revocación durante la espera. Los demás cubrieron recorridos, permisos, aislamiento y reintentos. Estos resultados no sustituyen las pruebas de pantalla ni la observación independiente.

## Candidato y entorno iniciales

- Rama `codex/beta-https`, Git, [CI](https://github.com/JuanBZ92/TravelCompanion/actions/runs/50476990186) y último despliegue `live` de TravelCompanion Beta en Render coinciden en `9b4849baf6b65674b5adb9f5c6e6b35d1c097d24`. La compilación de la CI es evidencia previa. Se probó el APK HTTPS firmado de la beta, distinto del artefacto con dominio reservado.
- `com.yuku.travelcompanion.beta` 1.0 (155), SHA-256 del APK instalado `8F41D549468283AB8F96026B6A0EC26799069BE8EFCEC1114F136069CA181C7C`, igual al candidato de `artifacts/beta06/RESULTADOS.md`. Verificación con `adb shell pm path`, `sha256sum` y `dumpsys package`.
- SM-S948B, Android 17. Tamaño 1440 × 3120, densidad 600, escala 1, modo nocturno activo, rotación automática activa y orientación inicial 0. Sistema es-ES. Ubicación precisa y aproximada denegadas. Sin túneles ADB. Interacciones nativas por USB con el teléfono desbloqueado. Acceso por PIN sin biometría. TalkBack sin ejecutar por preferencia del titular.
- Comprobaciones con `render deploys list` solo en el servicio de beta, GET `/health` y `/health/ready` por HTTPS en `travelcompanion-beta.onrender.com`. Ambas 200, estado disponible y base OK. Evidencia local en `artifacts/beta06/physical/m11-00/`, fuera de Git. Los números citados son prefijos de capturas de la ventana de la app. Sin credenciales en el informe.

## Criterios de salida y alcance por APK

La matriz distingue las comprobaciones físicas de R10 (168), R7 (165) y R6 (164), las de laboratorio de R8, R11 y R12 y las pruebas de lógica de R9.

| ID | Control | Resultado y límite |
|---|---|---|
| A01 | Escritura y reingreso por HTTPS | **Pasa en 168**. R10-01, R10-05 y R10-07. V7 conservó sus tres ID y una sola cena. Revisión 14 → 15 → 16 tras escribir, releer por PIN y restituir. También pasó en 164 y 165. Repetir para acreditar el binario final. |
| A02 | Free, MAP-01/02 | **Pasó el recorrido físico de 168**. R10-02 y R10-03, 16/16 toques y 5/5 salidas. La ciudad sin marcadores se comprobó en la revisión de laboratorio 165. R11 descubrió un fallo en la primera instalación de 168. R12 confirma la corrección en emuladores. Repetir A02 en Samsung con 169. |
| A03 | V7, V14, V21 y S03–S08 | **Parcial**. R10 comprobó reingreso, cancelación y descarte en V7, búsqueda y recuperación en V14 y copia y edición sin red en V21. R8 cubrió el corte en mitad de la respuesta y tres perfiles restringidos. S07 en laboratorio. Faltan las altas remotas independientes y condiciones de S06 y S08. |
| A04 | V7 independiente | Diferida por el titular. Pendiente de una persona ajena al desarrollo. |
| A05 | Revisión final | **Parcial**. Se restauró la base inicial en laboratorio. R7 y R8 verifican la firma y la reconstrucción de 165 y 168, con 385 insumos y 120 archivos de los proyectos de prueba y auxiliares. R10 verificó el APK instalado y la restitución de los datos. R12 repitió la reconstrucción para el 169. Sin aprobación hasta completar A01–A04 y revisar el expediente del candidato definitivo. |

### A01 · Control

Sesión de comprobación independiente con acceso Builder. Antes, `GET /api/mobile/builder/setup` y `GET /api/me/schedule` confirmaron revisión 2 y una actividad. En el teléfono se abrió el viaje con PIN, se añadió «QA M11 Control» el 12/05/2027 al mediodía y se pulsó Agregar dos veces seguidas. Se vio el botón desactivado durante el guardado. Otra sesión confirmó revisión 3 y dos actividades totales, una sola con el nuevo título y fecha. Se cotejaron titular, viaje e ID anterior mediante huella en memoria. Las sesiones auxiliares se cerraron. En el Samsung se cerró sesión, se volvió a ingresar con PIN y se vieron las dos actividades. Evidencia 33, 37–40.

**Dato para la próxima ejecución.** La comprobación anterior `Smoke-VerifiedBeta.ps1` asume que Control tiene como máximo revisión 2. El estado cambió deliberadamente. Evitar ejecutar el guion de altas sobre la misma base sin renovar los datos de prueba. Conservar la evidencia previa como histórica.

### A02 · Mapa Free sin cuenta

| Caso | ES 100 % | EN 100 % | ES y EN 150 % |
|---|---|---|---|
| Tokio. Tocar el azul superpuesto y el rojo directamente | 02–05. Galería 13/66 y ficha con pase 22/66 | 21–23. Mismas selecciones | Pendiente |
| Kioto. Repetir ambos toques | 09–11. Galería 12/65 y ficha con pase 22/65 | 27–29. Mismas selecciones | Pendiente |
| Flechas, cierre, Osaka y vuelta a Tokio | 06–08, 12–14 | 24–26, 30–32 | Pendiente |

- S01. Se vio cartografía real. El azul con tilde queda por encima de otros pines al abrir. La selección dorada conserva la tilde o el candado y queda visible sobre la ficha. Las fichas restringidas ocultan nombre y detalle. En un toque intermedio en Tokio la selección no cambió (04). Otro toque directo sobre un candado bien visible sí abrió la ficha (05). Los textos del catálogo sintético no necesariamente cambian de idioma.
- S02. Flechas 22 → 23 → 22 y cierre sin selección dorada residual. Tokio muestra 2 gratuitos y 64 con pase, Kioto 2 y 63, Osaka 0 y 65. Volver a Tokio restaura sus marcadores. Se ven la acción de 30 minutos y Cambiar PIN. Cinco salidas Free al inicio, incluidas pulsaciones dobles, con el mismo proceso. Atrás y reapertura tras la primera mantuvieron el inicio. La ciudad sin gratuitos tiene 65 marcadores y no cubre ciudad vacía.
- Primer ingreso en «Crear mi viaje» mostró error de conexión. Tras reintentar apareció «Primero, las bases» (01). Cancelar llevó al mapa. El acceso directo al mapa requiere ese paso. Al iniciar en inglés apareció transitoriamente Maui, Hawái, con aviso de que no había ciudades (15–16). Se recuperó con Tokio sin cambiar datos. Revisar la indicación de carga y el encuadre inicial si se reproduce. Sin causa de red confirmada.
- Idioma limitado a este paquete mediante `cmd locale set-app-locales`, comprobado por textos visibles y restaurado a la lista original vacía. Se verificó el reinicio en español. La beta carece de ajuste de escala propio. Se preservó la configuración global. No se computa 150 % mediante zoom.

**S02 sin red en 155.** Tras cerrar V21, Free no mostró datos privados. Con la red deshabilitada solo para la beta, elegir Kioto desde Tokio produjo un error recuperable. Restablecer el tráfico y pulsar Reintentar recuperó los 65 marcadores de Kioto, incluidos los dos gratuitos. En un segundo corte, el doble toque en Cambiar PIN volvió al acceso. Atrás y reabrir conservaron el acceso inicial en el mismo proceso (165–169). Al terminar se verificó la cadena desactivada y el paquete permitido.

### A03 · Registro de viajes y fallos

**V7 · 10–16 de mayo de 2027, Tokio.** S03 pasa en el Samsung sobre HTTPS. Tras abrir con PIN se mostró el mapa completo. Entrar en Viaje abrió el alta de fechas y hotel. Se eligió Sakura QA del catálogo, visita flexible D1 y cena D3 a las 19:00, sin recordatorio (41–58). La propuesta de 7 días mostró 27 ideas. Descartarla conservó revisión 3 y los dos IDs originales. Se generó otra propuesta de un día, se reemplazó la primera idea, se desmarcaron todas y se añadió una sola (59–69). Una nueva sesión confirmó revisión 4, tres actividades y exactamente una de catálogo, Ueno Galería QA 09.

Al modificar el nombre vinculado al catálogo se invalidó la dirección del proveedor, como prevé [BuilderSetupViewModel](../../src/TravelCompanion.Mobile/ViewModels/BuilderSetupViewModel.cs). Se ingresó una dirección manual y se corrigió otra vez el nombre. La dirección manual y los tres IDs se conservaron. Se verificaron revisión 6 y nuevo ingreso por PIN (71–77).

**Observación reproducible en la captura 66.** Al reemplazar Ueno Galería QA 11 por QA 09, la explicación de cercanía de Ueno Ramen QA 10 siguió citando QA 11. R5 recoge el origen y el pendiente de API. La selección guardada correspondió al ID esperado.

**S07 · INT-01/02.** Pasaron 39/39 casos enfocados en laboratorio sobre la base `9b4849baf6b65674b5adb9f5c6e6b35d1c097d24`. API 16, de ellos 14 sobre PostgreSQL 17.10 local y dos en memoria. Lógica móvil 23. Ningún fallo u omisión. En V7 dos envíos simultáneos dieron una reserva y un incremento. Tras perder acuses, clientes nuevos recuperaron los mismos ID y revisiones 2 y 3 para dos acciones distintas, con un recibo y un consumo. Otro contenido con la misma clave recibió 409. Cancelación previa sin alta. En V14 una segunda sesión cambió el tren durante la generación. Generación y aplicación obsoletas recibieron 409, la recarga conservó el cambio y se pudo regenerar. El reinicio de la cola se simuló en las pruebas móviles. El doble toque de A01 sí fue físico. No se inyectaron fallos en Render.

En copia temporal de `git archive`, SDK 10.0.401, paquetes de caché local, PostgreSQL descartable en loopback con TLS y SCRAM. Se cerraron el clúster y sus esquemas. Comandos resumidos por proyecto.

```text
dotnet restore <proyecto> --source <cache-local> -p:NuGetAudit=false --disable-build-servers --verbosity minimal
dotnet test <proyecto> -c Release --no-restore --disable-build-servers --verbosity minimal --filter <selección> --logger trx --results-directory <temporal>
```

Selección de API en FreeBuilderTrialTests, PostgresDayPlanReplacementTests, PostgresDayPlanTests y PostgresItineraryIdempotencyTests. Selección móvil en DayPlanClientTests, DayPlannerViewModelTests, ItineraryCreationRetryTests y MobileItinerarySyncTests. Los resultados de repeticiones de un mismo caso no se suman.

**V14 · 1–14 de junio de 2027.** S04 parcial. Alta por PIN desde Viaje. Se comprobaron Tokio D1–5, Kioto D5–10 y Osaka D10–14, con dirección y hoteles Sakura QA, Kamo QA y Namba QA. D5 y D10 mostraron la base de llegada. Trenes Tokio–Kioto de 09:00 a 11:15 y Kioto–Osaka de 15:00 a 15:45 (78–93). Al aplicar D1–7 quedaron 27 recomendaciones y ambos trenes en revisión 4. Al aplicar D8–14 se añadieron 28 recomendaciones. En revisión 5 se contaron 57 actividades y la huella de las 28 de la primera semana, ordenadas por ID, no cambió (94–99). Se abrieron D7 y D8. En D5 las sugerencias posteriores eran de Kioto. En D10 eran de Kioto antes del tren y de Osaka después. Cambiar la llegada a las 15:40 dejó la primera semana intacta en revisión 6 y conservó los 57 IDs (110–113). La variante de Osaka sin oferta requiere otros datos.

**Incidencia M11-00-R1 · Agenda desactualizada tras aplicar una semana.** El 10 de junio ya se había visitado para guardar el tren. Tras aplicar las dos semanas, D8, D9 y D11 mostraron ideas. D10 mostró «Libre» por la mañana y al mediodía y solo el tren por la tarde. Volver de D11 o de Mapa no lo corrigió (99–105). La búsqueda local encontró el ramen del día 10 (107) y `/api/me/schedule` confirmó el tren y cuatro recomendaciones para ese día, sin cambio de revisión. Pasados más de dos minutos desde el guardado del tren, al ir a D9 y volver a D10 aparecieron las ideas (108–109). Se observó inconsistencia temporal, sin pérdida en el servidor.

En el APK 155 se investigó la invalidación de bootstrap al aplicar una propuesta. [ScheduleViewModel](../../src/TravelCompanion.Mobile/ViewModels/ScheduleViewModel.cs#L1203) conservaba días del mismo viaje y [MobileTodayStore](../../src/TravelCompanion.Mobile/Services/MobileTodayStore.cs#L14) admitía dos minutos de vigencia. Se ensayó la aplicación desde otra fecha y el regreso inmediato sin esperar el vencimiento. El [cambio de R1](../../src/TravelCompanion.Mobile/ViewModels/DayPlannerViewModel.cs#L441) se documenta más abajo.

**Repetición controlada en V14.** Calendario del 10 de junio, revisión 6. Se visitó D10 a las 13:27:28 (hora de Madrid) y se volvió a D8. Se generó para D8–10 y se guardó únicamente Kawaramachi Galería QA 09 de D10 a las 13:28:23. «Ver en mi viaje» abrió D8. La agenda de D10 a las 13:28:31 y 13:28:38, y tras volver desde D9 a las 13:29:03, seguía mostrando solo QA 27 en la mañana (171–183). Las tres últimas capturas tienen idéntico SHA-256 sin la barra del sistema. Ambos endpoints ya tenían la actividad. `/api/me/schedule` mostró revisión 7, los 57 IDs conservados y un único ID nuevo. `/api/mobile/today?date=2027-06-10` devolvió 200, las cuatro franjas y los mismos cinco identificadores de recomendaciones del día, incluido QA 09. El tren se cuenta aparte.

A las 13:29:35 seguía visible la misma captura (184). Pasar a D9 y regresar a D10 a las 13:29:40 mostró QA 09 y QA 27 juntas (185). El servidor ya había confirmado y la nueva idea tardó en aparecer en la agenda. No hizo falta repetir el alta. Se toma esta comprobación como control negativo para la corrección.

**V21 · 1–21 de julio de 2027.** S05 parcial. Desde el alta por PIN se guardaron Tokio D1–8 (Sakura QA), Kioto D8–15 (Kamo QA), Osaka D15–18 (Namba QA) y Tokio D18–21 (Ueno QA). La revisión 1 contenía cuatro direcciones y ninguna actividad. Se cargaron dos trenes en D8 y D15 de 15:00 a 16:00 y una cena fija D20 a las 19:00. Evidencia 114–129.

| Semana aplicada desde el APK | Revisión | Ideas agregadas | Actividades acumuladas en la API |
|---|---|---|---|
| 1–7 | 5 | 28 | 31 |
| 8–14 | 6 | 28 | 59 |
| 15–21 | 7 | 27 | 86 |

Se contrastaron respuestas de sesiones independientes con una huella de los elementos de cada semana ordenados por ID. Las semanas anteriores permanecieron iguales al añadir la siguiente. D8 y D15 se planificaron al principio de la nueva ventana y el orden de las ciudades respetó los trenes. Al volver a Tokio se conservó Sakura QA al inicio y se usó Ueno QA desde D18. Se abrieron los límites D7/8 y D14/15, D18, D20 y D21 (130–142). Para comprobar R1 se visitaron D9 y D20 antes y después de sus respectivas semanas. En estos dos casos aparecieron las ideas correctas en el Samsung. Esta diferencia impide atribuir R1 a todo día visitado.

**Descarga.** En D21 se inició «Guardar para usar sin conexión». Al volver a Viaje apareció «Listo sin conexión» (145). Se inició otra descarga y se interrumpió cambiando de pestaña. Al volver se leyó «Descarga incompleta. Se conserva la última copia disponible» (147). El primer cambio de pestaña que llegó a mostrar «Listo» se computa aparte. El mensaje de disponibilidad por sí solo no acredita una lectura sin API.

El inicio en caliente de la beta conservó el aviso de descarga interrumpida. El D20 se cambió la hora de la cena de 19:00 a 19:30. Una sesión HTTPS independiente confirmó una cena, los 86 IDs anteriores, revisión 8 y las mismas huellas de D1–7 y D8–14. El reintento de descarga terminó en «Listo sin conexión» (148–153).

**Aislamiento de red para el ensayo físico.** Se comprobó que la cadena de diagnóstico de Android estaba desactivada, que los 682 paquetes del único usuario estaban permitidos y que la beta tenía UID exclusivo. Se usó `cmd connectivity set-package-networking-enabled` exclusivamente en `com.yuku.travelcompanion.beta` con `set-chain3-enabled` y restauración en el teléfono y en el controlador. Se comprobó `enabled/deny` durante el corte y `disabled/allow` al salir. No se desconectó el Wi-Fi o la red móvil.

En dos arranques en frío con el perfil inicial apareció la solicitud biométrica del sistema. Ambos quedaron fuera de la prueba de PIN. Se canceló el aviso visible, se ingresó con PIN sintético al recuperar red y se eligió «PIN o código por correo» en la cuenta V21 de la beta. El [texto de la app](../../src/TravelCompanion.Mobile/Localization/AppResources.es.resx#L1001) aclara que esta forma de verificar el acceso requiere conexión.

**S05 · Reanudación y edición sin red.** Se bloqueó el tráfico del paquete, se envió la beta a segundo plano y se reabrió con la sesión vigente. Se verificaron los días 1, 2, 8, 15, 18, 20 y 21, bases de las tres semanas y los dos trenes (154–156). D2 no se había abierto desde la descarga. La cartografía sin red queda fuera del criterio.

Se editó la cena del D20 para volver a las 19:00. Guardar durante el corte dejó el valor escrito visible y un aviso de conexión. En paralelo, una sesión independiente contra la API seguía mostrando la revisión 8 con la cena a las 19:30. Después de restituir la red se pulsó Guardar una vez. Se comprobó revisión 9, una sola cena a las 19:00 y los mismos 86 identificadores. Las huellas de las tres semanas volvieron a coincidir con las de la revisión 7. El estado de la descarga indicó que había una actualización disponible (157–163).

La copia se actualizó después de esa edición y se verificó «Listo sin conexión» a las 13:20 en la beta (164). Continuó disponible al reanudar. Tras el arranque en frío de V21 con la preferencia de PIN, la app mostró el inicio. En una segunda prueba se confirmó el PIN con la red del paquete bloqueada. Mostró «No podemos conectar en este momento» y mantuvo la agenda oculta. Reintentar tras restaurar la red abrió el día 1 del viaje con la descarga vigente. Es el comportamiento previsto para el acceso por PIN. No hay captura del teclado ni del PIN. Tras cerrar sesión, pulsar Atrás y reabrir la app se mantuvo el inicio. Free volvió a mostrar solo los marcadores públicos o restringidos (165).

**S06 y S08 en 155.** Inicio Free anónimo y sesiones independientes de Control, V7, V14 y V21. Se cerró sesión antes de cada cambio de titular. Cada alta partió de un viaje nuevo en el editor, sin datos del anterior en las pantallas revisadas. Esta primera ronda conservó la misma instalación. Las reinstalaciones se hicieron después en 156. Se ejercitaron teclado, fechas, horas, mapas, fichas, desplazamiento y estados de carga, error y reintento. La reanudación offline pasó con sesión vigente. En el teléfono quedan sin certificar revocación del permiso, expiración, solo lectura, respuestas tardías, dos viajes del mismo titular, textos ampliados y la totalidad de los objetivos táctiles.

**Regresión automatizada.** Sobre la misma revisión en un segundo directorio temporal se repitieron los comandos anteriores sin filtro para Mobile.Tests (1.042/1.042) y Shared.Tests (122/122). Sin omisiones ni fallos. Las 23 pruebas móviles enfocadas están incluidas en la suite completa. Entre las clases ejecutadas están FreeMapViewModelTests, FreeMapStoreTests, LocationServiceTests, BuilderSetupViewModelTests, ItineraryEditorTimeTests, TripCityScopeTests, OfflinePreparationTests, MobileItinerarySyncTests, OfflineCacheProtectionTests y SessionLogoutCoordinatorTests. Cubren, entre otros, ciudad vacía, caché y reintento, denegación de ubicación, cambios de base, sincronización, revocación y separación de sesiones en lógica. Pruebas independientes de los gestos en Android. Los TRX y la copia del segundo ensayo quedaron en `%TEMP%\tc-m11-check-1a508c8187934ee6958849c5921ffc8f` tras el rechazo de la limpieza recursiva por el entorno.

## R1 · Segundo candidato en MAUI 10

**Causa comprobada.** [Aplicar en el planificador](../../src/TravelCompanion.Mobile/ViewModels/DayPlannerViewModel.cs#L434) marcaba el arranque para recarga. Faltaba publicar las actividades confirmadas y retirar las vistas diarias en caché. Sin el evento, [la agenda](../../src/TravelCompanion.Mobile/ViewModels/ScheduleViewModel.cs#L2114) podía conservar los datos antiguos de otra fecha. La búsqueda y las dos lecturas del servidor permitieron descartar pérdida del alta.

**Corrección local.** Se reutilizó el flujo de [confirmación del editor](../../src/TravelCompanion.Mobile/ViewModels/ItineraryItemEditorViewModel.cs#L669). Se invalida la copia de Hoy y se publica la selección completa como una sola revisión. Si el acuse es anterior al viaje conocido, se conserva la revisión superior y se solicita recarga. Se verifica el contexto de la sesión antes de publicar y se conserva la confirmación aunque la pantalla se cierre. Sin cambios de contrato, proyecto ni backend.

| Comprobación | Resultado |
|---|---|
| Antes del cambio, dos pruebas de publicación | Falló la de [aplicación desde el planificador](../../tests/TravelCompanion.Mobile.Tests/DayPlannerViewModelTests.cs#L139). El [almacén](../../tests/TravelCompanion.Mobile.Tests/MobileItinerarySyncTests.cs#L207) ya podía publicar varias actividades y repetir el acuse sin duplicarlas. |
| Antes de proteger el acuse antiguo | Fallaron ambas variantes. Acuse 6, opciones 7 y caché 5 o 7. |
| Regresión focalizada final en Release | 161/161. DayPlannerViewModelTests, MobileItinerarySyncTests, BuilderSetupViewModelTests y MobileBootstrapConcurrencyTests. Incluye confirmación al salir de la sesión. |
| Suites completas en Release | Mobile.Tests 1.047/1.047, incluidas las 161. Shared.Tests 122/122 sobre las fuentes compartidas sin cambios. Cero omisiones. Los 16 casos de API corresponden al servidor original, sin modificaciones. |
| Android Release | Compiló con 0 errores y 210 advertencias XC0025 de bindings XAML con origen explícito. No se modificó XAML. `apksigner verify --print-certs` validó ambos APK y el mismo certificado. `aapt dump badging` confirmó el paquete, código 156, API de compilación 36, arm64-v8a y x86_64. |

**Cobertura adicional de laboratorio en la suite móvil.** S02 ciudad vacía y respuesta tras salir en FreeMapViewModelTests y FreeMapStoreTests. S06 incluye expiración y solo lectura en ItineraryEditorAccessTests, sesión o viaje anterior en ItineraryEditorContextTests, revocación en AssistantExpressFlowTests, aislamiento de la descarga en TripPreparationProgressTests y del día en TripDayContextTests. Son controles de lógica. Las pantallas nativas y las respuestas reales de Render se evalúan aparte.

### Reproducción del candidato local

Directorio `artifacts/beta06/physical/m11-00/r1/` fuera de Git. SDK 10.0.401, MAUI Controls/Core/Essentials 10.0.60, Java 21.0.8, ADB 36.0.0. El código de versión se pasó al compilar. El proyecto conserva 155. El identificador de Git por sí solo corresponde a la versión anterior.

| Archivo local | SHA-256 |
|---|---|
| TravelCompanion-beta-156.apk | `E93D54402782E20AF756FD429D2968F923F01510DF5F30F3A0275545CDEA59D5` |
| agenda.patch, diferencias de código y pruebas respecto de la base Git | `D587C31DB33D89F4F6AB58258BF55F7CAF8A776B9958FDEEB87392F3AC0692D6` |
| candidate-after.sha256, 382 fuentes e insumos | `95AB14DCF3742721DDD3F378C7CA89EB1A5CF40BC71A19033549CE7650EB26D8` |
| resolved-packages.txt, grafo resuelto | `1A1993974DCD9B3F8A87D760A391FD94B100BD70F03790D9840E9952B0B0A243` |

Los manifiestos anterior y posterior al build coinciden. El único cambio de los 382 archivos frente a 155 fue DayPlannerViewModel.cs. Se conservaron los TRX `before`, `old-receipt-before`, `regression`, `mobile-final`, `shared-release` y el registro `candidate.log`. Ejecución resumida, con la caché local de paquetes, sin auditoría online de NuGet.

```powershell
$out = 'artifacts/beta06/physical/m11-00/r1'
$mobile = 'src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj'
$common = @('-p:NuGetAudit=false', "-p:RestoreSources=$HOME/.nuget/packages", '--verbosity', 'minimal', '--disable-build-servers')
$beta = @('-p:TravelCompanionBeta=true', '-p:TravelCompanionBetaApiBaseUrl=https://travelcompanion-beta.onrender.com', '-p:AndroidPackageFormats=apk', '-p:ApplicationVersion=156')
dotnet restore $mobile -p:TargetFramework=net10.0-android --artifacts-path "$out/android" @common @beta
dotnet restore src/TravelCompanion.Shared/TravelCompanion.Shared.csproj --artifacts-path "$out/android" @common
dotnet build $mobile -c Release -f net10.0-android --no-restore --no-incremental --artifacts-path "$out/android" @common @beta
# Cada suite por separado, con nombre TRX único y --filter adicional en la ejecución enfocada.
dotnet test tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj -c Release --artifacts-path "$out/logic" @common --logger 'trx;LogFileName=mobile-final.trx' --results-directory $out
dotnet test tests/TravelCompanion.Shared.Tests/TravelCompanion.Shared.Tests.csproj -c Release --artifacts-path "$out/logic" @common --logger 'trx;LogFileName=shared-release.trx' --results-directory $out
```

### Comprobaciones independientes de la instalación

Se volvieron a verificar el SHA desplegado, `/health` y `/health/ready` (200, base OK). Antes de instalar 156 se inició y cerró una nueva sesión por cada alias sintético. Se comprobaron los siguientes puntos de partida, sin volver a generar los viajes.

| Alias | Revisión | Actividades | Otros controles |
|---|---|---|---|
| Control | 3 | 2 | Una sola alta QA M11 |
| V7 | 6 | 3 | Una recomendación y dirección de hotel presente |
| V14 | 7 | 58 | D10 con las cinco recomendaciones tanto en Hoy como en la agenda, un tren y un solo QA 09. Los 57 ID anteriores se conservan. |
| V21 | 9 | 86 | Cuatro estancias con dirección, 28, 29 y 29 actividades por semana |

**Ampliación S04 y S06 en laboratorio.** Nueve casos adicionales de API aprobados sin omisiones en el directorio temporal de la segunda ejecución. Se cotejaron las fuentes con la copia de Git antes de ejecutar. El [recorrido HTTP](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.BetaJourneys.cs#L19) ensayó V7, V14 con y sin oferta en Osaka y V21. En las fechas exclusivas de Osaka sin catálogo quedaron huecos. El contador de Google Places fue cero en las cuatro variantes. [DayPlanServiceTests](../../tests/TravelCompanion.Api.Tests/DayPlanServiceTests.cs#L311) confirmó que un catálogo vacío no consume una generación, que ambos modos sin edición no pueden generar o aplicar y que un permiso retirado impide aplicar. Se probó además la revocación por cierre de sesión repetido sin perjudicar otra cuenta. Resumen por caso en `r1/beta-extra-summary.txt`. No se retiraron permisos ni se cambió el catálogo de Render.

```powershell
$filter = 'FullyQualifiedName~FreeBuilderTrialTests.Beta_journey_preserves_each_week|FullyQualifiedName~DayPlanServiceTests.Empty_catalog_does_not_consume_generation|FullyQualifiedName~DayPlanServiceTests.Read_only_session_cannot_generate_or_apply|FullyQualifiedName~DayPlanServiceTests.Apply_rechecks_revoked_access_and_cannot_write_from_a_stale_session|FullyQualifiedName~FreeBuilderTrialTests.Logout_revokes_the_presented_token'
dotnet test tests/TravelCompanion.Api.Tests/TravelCompanion.Api.Tests.csproj -c Release @common --filter $filter --logger 'trx;LogFileName=beta-extra.trx' --results-directory $temporal
```

### Samsung · APK 156

Se cerró la sesión de V14, se comprobó la huella de 155 y se actualizó únicamente `com.yuku.travelcompanion.beta` mediante `adb install -r` del APK firmado. Instalación correcta. Código 156 y SHA-256 de `base.apk` idéntico al archivo preservado. El ingreso con PIN abrió el D1 (186).

**A01, S04 y R1-01/02 aprobados para la reproducción de V14.** De las 12 ideas para D8–10 se seleccionó solo Gion Galería QA 27 de la mañana de D10. Según las marcas de las capturas locales, la visita previa a D10 fue a las 13:57:24, la pantalla de guardado apareció a las 13:58:13 y la primera vuelta a D10 a las 13:58:21 ya mostraba Gion. Son 57 segundos entre las capturas de D10 y 8 segundos entre las de guardado y vuelta al día. Son intervalos del recorrido, no una medición de latencia de red. No hizo falta esperar 120 segundos ni actualizar manualmente. Al desplazarse se verificaron las otras dos actividades de la mañana, Kawaramachi QA 09 y QA 27 (187–198).

Antes del envío se comprobó revisión 7 con 58 ID. Tras el alta y nuevamente después de salir y volver a entrar por PIN (199–201), sendas sesiones independientes confirmaron revisión 8 con los mismos 58 ID y una sola alta. Hoy y la agenda devolvieron las seis recomendaciones de D10 y se conservó el tren. Sin reenvío del cambio.

**R1-03 en el dispositivo.** Se descargó V14. Con la red denegada solo a la beta, se puso en segundo plano, se reabrió y se cambió de D9 a D10. Estaban las tres visitas de la mañana, incluida Gion (202–204). Se restauró la conectividad del paquete. Las confirmaciones tardías y la cancelación se comprobaron en laboratorio.

**S05 en 156.** Tras cerrar V14 se ingresó con V21. El D1 de julio recuperó la descarga previa y se completó otra a las 14:00 (205–206). El UID era exclusivo de la beta. Se volvieron a comprobar los 682 paquetes permitidos antes de habilitar el corte. Sin tráfico para la beta se envió a segundo plano y se reabrió. Se verificaron D1, D7, D8, D14, D15, D18 y D21. Se vieron Sakura QA hasta D7, Kamo QA en D8 y D14, Namba QA en D15 y Ueno QA en D18 y D21. Las capturas 208–213 cubren los límites y el regreso. Para D1 se conserva la comprobación por texto de la interfaz. Se descartó la captura 207 y su mosaico porque se superpuso una notificación externa. Desde 214 se excluye un margen superior mayor. Se comprobó que la denegación seguía activa en D21 y se restauró al salir. Otra sesión confirmó revisión 9, 86 actividades y las mismas huellas por semana.

**S01 y S02 en 156, escala 100 %.** Tras salir de V21, Free no mostró datos privados. En español se tocaron los marcadores de Tokio (214–219) y Kioto (220–225), Osaka y el retorno a Tokio (226–227). En inglés se verificó la misma secuencia en 245–258. Azul con tilde, candado rojo, selección dorada, nombre oculto con pase, flechas 22 → 23 → 22 y cierre. En ambos idiomas, selección de las fichas gratuitas 13/66 y 12/65. Osaka mostró 0 gratuitos y 65 con pase. Se comprobó el retorno a español y la lista de idiomas de la aplicación vacía.

**Arranque en inglés.** Cambiar el idioma de la beta en caliente no bastó. En el primer arranque en frío se reprodujo el encuadre transitorio de Hawái y el aviso de ciudad vacía (228–230). Tokio apareció después (231). Los gestos programados antes de tener el mapa listo terminaron en la pantalla del pase, sin iniciar compras. Se descartó la secuencia como prueba de pines. La repetición esperó los recuentos de la ciudad y comprobó el tipo de cada ficha antes de continuar. Queda por distinguir una respuesta temporalmente vacía del estado de inicialización. No se asigna causa a la API sin una traza.

**S02 y S06 en 156.** Tras restaurar el idioma, se cortó la red solo a la beta. Doble toque en Cambiar PIN, Atrás y reapertura devolvieron el acceso sin revelar datos privados. Se restableció el tráfico y se realizaron otras cuatro entradas Free con salida por PIN, con doble toque en la tercera y quinta. Los cinco ciclos terminaron en el acceso con el mismo proceso. Se ingresó con V7 y no aparecieron datos de V14 ni V21.

**S03 y S08 en 156.** Se identificaron en el teléfono el hotel renombrado, la visita y la única idea de D1 y la cena de D3 a las 19:00. El detalle de la cena muestra el nombre personal y el estado de dirección no disponible (259–263). Se generó una propuesta de 7 días con 27 ideas, se reemplazó la primera, se descartó la propuesta y se volvió a la agenda. No se aplicó una segunda idea al V7 que ya tenía una (264–271). Las sesiones HTTPS anterior y posterior acreditaron revisión 6, los mismos tres ID y la dirección del hotel. Con una nueva copia, sesión vigente y tráfico del paquete denegado se recuperaron D1 y D3 tras reanudar (272–274). Se restableció el acceso a la red, se cerró sesión y se dejó la pantalla de acceso en español.

**Dos límites observados.** El reemplazo de Ueno QA por Ueno Galería QA 19 volvió a dejar en la siguiente idea una explicación que citaba Ueno QA (266–267). Conviene revisar cómo se recalcula esa referencia al sustituir paradas. Los datos no acreditan un cambio del ID de la segunda parada. En la muestra de objetivos táctiles se contrastaron los rectángulos nativos con 180 píxeles para 48 dp a densidad 600. En el detalle de la cena los 10 controles habilitados y en la parte inferior del planificador los 9 habilitados alcanzaron el umbral en la muestra. Antes de desplazar la lista hubo rectángulos recortados por el borde de la ventana. No se computan como medidas de controles completos. Falta cobertura del resto de pantallas.

### FIN-01 · Reinstalaciones autorizadas de la beta 156

Se conservó una copia del APK firmado. En cada ciclo se verificaron paquete, versión, firma y huella antes de quitar exclusivamente la beta. Se confirmó la ausencia del paquete, se instaló sin la opción de actualización, se limpiaron los datos del paquete recién instalado para excluir restauraciones automáticas y se verificó la fecha de primera instalación y la huella de `base.apk`. Sin túneles, sin cambiar escala, orientación o idioma del sistema. En el arranque se exigió acceso anónimo y formulario inicial sin datos de otro viaje antes de usar el PIN correspondiente.

```text
adb uninstall com.yuku.travelcompanion.beta
adb shell pm path com.yuku.travelcompanion.beta
adb install artifacts/beta06/physical/m11-00/r1/TravelCompanion-beta-156.apk
adb shell pm clear --user 0 com.yuku.travelcompanion.beta
adb shell pm path com.yuku.travelcompanion.beta
adb shell sha256sum <ruta de base.apk obtenida en la última consulta>
```

**Alcance de los datos.** La reinstalación sí elimina la copia local. Conserva los viajes sintéticos en Render que se crearon desde cero en la ronda de 155. [InternalBetaAccounts](../../src/TravelCompanion.Api/Data/InternalBetaAccounts.cs#L12) define cuatro alias y conserva los ya creados. La nueva ronda prueba la recuperación remota en instalaciones independientes. No se repitió la creación completa sobre cuentas en blanco, no se reinició la base, no se rotaron PIN y no se eliminaron viajes.

**V7 · 14:22:57.** Desde Crear mi viaje se revisó el formulario vacío y se canceló. Tokio mostró 2 gratuitos y 64 con pase. Se tocaron el azul 13/66 y el restringido 22/66. Al cambiar a PIN aparecieron la dirección guardada en la API, el hotel renombrado y las tres actividades esperadas. Se comprobó que no había descarga al entrar y se obtuvo una nueva. Con la red deshabilitada solo para la beta y tras reanudar, se verificaron la visita y la idea de D1, la cena de D3 a las 19:00 y la base de D7. En una segunda sesión se confirmaron revisión 6 y los mismos tres ID. Capturas 275–281, registro `r1/clean-V7.txt`.

**V14 · 14:25:42.** Se repitió el acceso desde Free. En Kioto se comprobaron las fichas 12/65 y 22/65 antes de ingresar con el PIN de V14. Se visitaron D1, D5, D7, D8 y D10, con el hotel de llegada en D5 y D10. D10 conservaba las tres visitas de la mañana, incluida Gion. Capturas 282–298, registro `r1/clean-V14.txt`.

Se editaron ambas llegadas y se restauraron sus valores de partida desde el editor del teléfono. Cada fila se verificó con una sesión HTTPS independiente. Los cuatro guardados conservaron los 59 ID. Se cotejaron huellas de los objetos de agenda por semana ordenados por ID.

| Revisión confirmada | D5, Tokio a Kioto | D10, Kioto a Osaka | Coincidencia con los datos iniciales |
|---|---|---|---|
| 8 | 09:00–11:15 | 15:00–15:40 | Referencia con 28 y 31 actividades |
| 9 | 09:00–11:10 | 15:00–15:40 | Segunda semana intacta |
| 10 | 09:00–11:15 | 15:00–15:40 | Ambas semanas iguales |
| 11 | 09:00–11:15 | 15:00–15:45 | Primera semana intacta |
| 12 | 09:00–11:15 | 15:00–15:40 | Ambas semanas iguales |

La descarga no estaba disponible al entrar. Se generó una copia desde el APK 156. Al volver del segundo plano con la red de la beta denegada se verificaron Gion, el tren con llegada a las 15:40 y la base de D14. Se comprobó el corte hasta D14 y la restitución de la red. Capturas 299–306.

**V21 · 14:31:09.** Desde Free se verificó Osaka con cero gratuitos y 65 lugares con pase. Se volvió a Tokio y se ingresó con el PIN de V21. La app no contaba con una descarga al entrar. La primera descarga terminó correctamente y se interrumpió la siguiente al salir de la pestaña. La interfaz indicó que conservaba la última copia disponible. Con el acceso de red denegado solo a la beta se envió a segundo plano y se reabrió. Se comprobaron los días indicados, incluidos los que todavía no se habían visitado en esta instalación.

| Día de julio de 2027 | Base observada sin API | Capturas |
|---|---|---|
| 1 y 7 | Sakura QA | 311–312 |
| 8 y 14 | Kamo QA | 313–314 |
| 15 | Namba QA | 315 |
| 18 y 21 | Ueno QA | 316–317 |

El corte siguió activo hasta D21. Se restauró la conectividad y se comprobó el estado de la API. Una nueva sesión verificó revisión 9, las cuatro direcciones, los 86 ID sin cambios y la misma huella de cada semana. El backend seguía en `9b4849b`, ambas comprobaciones HTTPS dieron 200 y la base estaba disponible. Capturas 307–317 y registro `r1/clean-V21.txt`.

**S05 e INT-04 · Edición y recuperación en la instalación limpia de V21.** En el primer intento de navegar a D20 se pulsó por coordenadas el D21 ya seleccionado. El [control de días](../../src/TravelCompanion.Mobile/Pages/SchedulePage.xaml.cs#L275) ejecuta en ese caso el [mapa de la estancia](../../src/TravelCompanion.Mobile/ViewModels/ScheduleViewModel.cs#L283). Al perder el foco se detuvieron las acciones. No se detectó una excepción fatal de la beta. Para el ensayo válido se usó la etiqueta 20/7, que en esa posición no coincidía con el centro de la pantalla.

| Paso en el Samsung | Comprobación HTTPS independiente | Evidencia |
|---|---|---|
| Abrir Cena fija V21 de D20 | Revisión 9, una cena a las 19:00, 86 actividades | 318–319 |
| Denegar el tráfico a la beta y guardar 19:30 | Con la denegación aún activa, la API conservaba revisión 9 y 19:00. El editor mantuvo 19:30 y mostró error de conexión. | 320–321 |
| Reconectar y pulsar Guardar una vez | Revisión 10, una cena a las 19:30 y los 86 ID originales. Semanas 1 y 2 sin cambios. | 322–324 |
| Restituir las 19:00 con un segundo guardado deliberado | Revisión 11, una cena, mismos 86 ID y las tres huellas de semana iguales a las de revisión 9. | 325–326 |
| Reintentar la descarga interrumpida y volver a desconectar el paquete | Descarga completa. Tras reanudar, D20 mostraba las 19:00 desde la copia actualizada. Al finalizar se verificó la restauración de la red. | 327–328 |

El reintento requirió una pulsación de la persona usuaria. En la primera comprobación tras pulsarla, el botón de guardado seguía deshabilitado y se veía el indicador de progreso. Se esperó a que reapareciera la agenda sin repetir la operación. La observación confirma un cambio efectivo por guardado y ausencia de duplicados. No se infiere un conteo de solicitudes de red a partir de las revisiones.

### S08 · Fichas en ES y EN en el APK 156

Se volvió a entrar por PIN con V7 después de cerrar V21. En inglés se conservaron el nombre personal de la cena y las 19:00. El tipo se mostró como «Event» y el aviso como «Address not available» tanto en el espacio del mapa como en la ficha. En español se vio «Evento» y «Dirección no disponible». Para Ueno Galería QA 09 se verificaron mapa con cartografía, título, dirección del catálogo y rótulo de recomendación en ambos idiomas. Las notas del catálogo no se traducen. Se verificaron Atrás y el regreso al itinerario. Evidencia 262, 329–334. Los dos casos de [ScheduleItemDetailTests](../../tests/TravelCompanion.Mobile.Tests/ScheduleItemDetailTests.cs#L12) pasaron dentro de las 1.047 pruebas de lógica.

**Límite táctil de UX-02.** En el Samsung, 48 dp equivalen a 180 píxeles a densidad 600. En el detalle sin dirección los 10 objetivos habilitados medidos en EN y ES alcanzaron el umbral. Con dirección, los cuatro [botones de acciones](../../src/TravelCompanion.Mobile/Pages/ScheduleItemDetailPage.xaml#L147) estuvieron parcialmente recortados al principio. Tras desplazar la ficha se midieron completamente en español y superaron o igualaron el mínimo. El zoom nativo quedó por debajo del umbral. Ver R2 para la reproducción y corrección. La caja del marcador del SDK en la ficha midió 109 × 150 px. El muestreo posterior del área efectiva está en R2-06. TalkBack sin ejecutar.

Se restauró el idioma de la beta a la lista original vacía y se comprobó el inicio en español. Al finalizar la última consulta de V7 se cerró sesión. Se verificó la red permitida, cadena de prueba desactivada, ausencia de túneles, ubicación denegada y configuración original de pantalla.

### S06 · Aislamiento en la API remota después de la prueba física

Se abrieron cuatro sesiones de prueba por HTTPS en la misma ronda con instancias de cliente independientes. Las cuatro devolvieron modo Builder, edición autorizada, cuatro titulares y cuatro viajes distintos. Se compararon el ID de viaje, la revisión y los ID de cada actividad antes y después de cerrar Control. No se guardaron credenciales ni se enviaron cambios de actividad.

| Sesión | Revisión y actividades iniciales | GET de agenda tras cerrar Control |
|---|---|---|
| Control | 3 y 2 | HTTP 401 en ambos intentos. Cada POST de cierre devolvió 204. |
| V7 | 6 y 3 | HTTP 200, misma revisión y mismos ID. |
| V14 | 8 y 59 | HTTP 200, misma revisión y mismos ID. |
| V21 | 9 y 86 | HTTP 200, misma revisión y mismos ID. |

Secuencia por `HttpClient` sin redirecciones ni cookies. Se enviaron `POST /api/auth/pin-login` y `GET /api/me/schedule` para cada alias. Para Control se repitió dos veces `POST /api/auth/logout` seguido de la lectura con la sesión cerrada. Se releyeron las tres agendas restantes y se cerraron las tres sesiones con HTTP 204.

**Límite.** Este ensayo confirma la invalidación de una sesión y que otra cuenta conserva su agenda. La [política de acceso](../../src/TravelCompanion.Api/Services/AccessGrantPolicy.cs#L30) distingue el estado de la suscripción del cierre de sesión. Para probar en pantalla el permiso revocado o vencido, la edición restringida y el cambio entre dos viajes del mismo titular hacen falta datos preparados para esos casos. No se alteró la vigencia de los cuatro accesos. La respuesta tardía al cambiar de contexto se cubrió en las pruebas de DayPlannerViewModelTests, sin inyección de retardos en Render.

### Dos observaciones para seguimiento

- **Explicación anterior tras reemplazar una parada.** La [API elige la referencia por una parada adyacente](../../src/TravelCompanion.Api/Services/TravelChatService.DayPlanning.cs#L426), [sustituye solo el elemento pedido](../../src/TravelCompanion.Api/Services/DayPlanService.cs#L195) y [el cliente actualiza solo esa fila](../../src/TravelCompanion.Mobile/ViewModels/DayPlannerViewModel.Replacement.cs#L79). La [prueba de contrato](../../tests/TravelCompanion.Api.Tests/DayPlanReplacementTests.cs#L44) exige que todas las demás paradas se serialicen de forma idéntica. La explicación puede quedar referida a la visita eliminada. Revisar por separado si la referencia sigue vigente al sustituir la idea vecina. Para corregirlo, preservar IDs, horarios y selección y permitir recalcular solo las justificaciones afectadas en ambos idiomas. No se modificó el backend durante M11-00.
- **Primera carga del mapa.** [LoadInitialAsync](../../src/TravelCompanion.Mobile/ViewModels/FreeMapViewModel.cs#L296) filtra la respuesta de ciudades y genera el aviso cuando no quedan ciudades utilizables. Para reproducir con diagnóstico, registrar solo estado HTTP, cantidad de ciudades utilizables, idioma y momento de la primera lista válida en laboratorio. Comprobar que el mensaje de reintento aparece ante un vacío real y que durante la carga no se presenta un destino ajeno al catálogo.

## R2 · Zoom en los mapas de Android

**Reproducción en 156.** En la ficha con dirección los botones nativos de ampliar y reducir ocupaban 158 × 148 y 158 × 152 px, frente a los 180 × 180 px exigidos a densidad 600. El árbol por sí solo no demostraba el tamaño efectivo. Se comprobó tocando a ambos lados de los límites, en x = 1235 y 1405, a la altura central de cada botón (y = 524 y 674). Ambos extremos distan 170 px entre sí. En las capturas 335–342, el recorte de cartografía de 1115 × 289 px se mantuvo idéntico según el umbral de cambio de más de 14 niveles en algún canal RGB. Al tocar en el centro, x = 1320, cambiaron 230 958 de 322 235 píxeles en cada operación. Esto confirmó el problema en el eje horizontal. El ensayo no mide tiempos de renderizado.

**Cambio.** [MapZoomControls](../../src/TravelCompanion.Mobile/Platforms/Android/MapZoomControls.cs) desactiva los dos botones de Google y usa dos botones de 48 dp con nombre localizado, conservando el mapa, gestos y marcadores nativos. Se asocia al mapa disponible y se desvincula de la cámara al cambiar el controlador. Se integró en [Free](../../src/TravelCompanion.Mobile/Pages/FreeMapPage.xaml.cs), [Mapa](../../src/TravelCompanion.Mobile/Pages/MapPage.xaml.cs), [detalle de actividad](../../src/TravelCompanion.Mobile/Pages/ScheduleItemDetailPage.xaml.cs) y [detalle de recomendación](../../src/TravelCompanion.Mobile/Pages/RecommendationDetailPage.xaml.cs). Se conserva el comportamiento de otras plataformas. Las dos pruebas de recursos ES/EN en [FreeMapViewModelTests](../../tests/TravelCompanion.Mobile.Tests/FreeMapViewModelTests.cs#L12) fallaron antes del cambio. Después pasaron las 154 pruebas enfocadas de mapas, detalle, planificador y sincronización. El tamaño efectivo se validó aparte en el teléfono.

**Candidato intermedio 157.** Se comprobó la firma, se reinstaló desde cero y se abrieron fichas gratuitas y con pase en Tokio y Kioto (343–350). Los controles sí medían 180 × 180 px, pero la tarjeta inicial del mapa Free los tapaba sin selección (348). Se descartó este APK. La corrección en 158 desplaza solo los controles por encima del resumen y usa el espacio ya reservado al seleccionar un pin. Se mantiene la cámara del mapa sin selección.

| Evidencia local, bajo `artifacts/beta06/physical/m11-00/` | SHA-256 |
|---|---|
| `r2/TravelCompanion-beta-157.apk` | `F2093E806C1348C4A6C019051E70A33733004D5B7B46AA7526836CBC74962F5F` |
| `r2/mobile-157.patch` | `35D57B2964553CECE4FB04AD4400B2E9D04C17909F886C3082465E3357116C27` |
| `r2/candidate-after.sha256` | `C755F41715D0E5C69AC3B74AC0DA9B3BDE3E8753999A1E618E0B56583114204C` |
| `r2b/mobile-158.patch`, incluye las dos correcciones y las pruebas | `0ED5BB99E529A230C1501D4CC3A3B462B46F266567EE7639E10B0AEBD4D26154` |
| `r2b/candidate-after.sha256`, 383 entradas | `0462E3BAAB53CAAE04A2C40144FF8AF01BF3FC54AD9FB7C6826AD9848E33FD22` |
| `r2b/TravelCompanion-beta-158.apk` | `C5185549217D085CF77397EB909CDAE08E7DE5A369F0CB094D720482BCAE682F` |

Se ejecutaron los comandos de R1 con los directorios y versiones de la tabla. Para la restauración de 158 se pasó además `-p:Configuration=Release`. El primer build falló con NETSDK1005 porque la restauración para Android dejó Shared sin el destino net10.0. Tras restaurar Shared por separado se repitió la compilación Release en el mismo directorio aislado. Resultado de 158, 0 errores y 210 advertencias XC0025. Mobile 1049/1049 y Shared 122/122, sin omisiones, registrados en `r2b/mobile-final.trx` y `r2b/shared-final.trx`. Los manifiestos de entrada y salida coinciden. El grafo resuelto coincide con R1. Se verificaron paquete, versión y continuidad de firma mediante aapt y apksigner. El manifiesto de fuentes y el parche identifican el código local sobre el SHA base. Se conservan ambos APK.

### Samsung · APK 158

La reinstalación de las 15:31:56 recuperó el inicio limpio. En ES 100 % el mapa mostró la ficha azul 13/66 y el candado 22/66 en Tokio. Se verificaron 22 → 23 → 22 y cierre. En Kioto se probaron 12/65 y 22/65. Tras cerrar la ficha los botones quedaron por encima del resumen (351–360). En x = 1236 y 1404, a seis píxeles de los dos bordes, se alternó ampliar y reducir. En el área de mapa de 1115 × 530 px, el control en reposo quedó sin cambios y cada uno de los cuatro toques modificó 388 321 píxeles con el umbral anterior (361–364). En EN 100 % se repitieron los dos tipos de pin y las flechas en ambas ciudades y la navegación a Osaka y vuelta a Tokio (367–380). Idioma de la app restaurado.

**Incidencia del estado de error.** La primera apertura de Free en inglés presentó cartografía de Hawái, el aviso de carga fallida y los controles parcialmente ocultos detrás de Retry (366). Al regresar al español se observó el mismo error. Reintentar recuperó Tokio (390). No se atribuye una causa al fallo de carga. Para 159, [FreeMapPage](../../src/TravelCompanion.Mobile/Pages/FreeMapPage.xaml.cs#L55) vincula la visibilidad del contenedor de mapa en Android a la disponibilidad de la vista previa de la ciudad. El aviso y el reintento quedan fuera de ese contenedor.

### Samsung · APK 159

**Candidato 159.** Instalación limpia a las 15:38:00. Se validó la firma, el código, el paquete y la igualdad exacta del APK instalado con la copia local. En `r2c`, bajo el mismo directorio de evidencia, se usaron los mismos comandos de Release que para 158, con el directorio y `ApplicationVersion` actualizados. La compilación terminó con 0 errores y 210 advertencias XC0025. Los TRX `mobile-final` y `shared-final` registran 1049/1049 y 122/122 pruebas aprobadas, sin omisiones. Los manifiestos de entrada y salida coinciden en los 383 archivos y el inventario de paquetes sigue idéntico al de 156. El parche incluye el nuevo archivo de controles, aún sin seguimiento en Git.

| Archivo en `r2c/` | SHA-256 |
|---|---|
| `TravelCompanion-beta-159.apk` | `6D68CE3873B94659F87E7D00CA8C9DBAF2DD6DA25818FEC91AD1687B8063FD6C` |
| `mobile-159.patch` | `C412065058A0B4BD140A1C72601E69E05A674B0A1E4204BE075A4F57D71B178A` |
| `candidate-after.sha256` | `FCFCDAD32E2B2A55DED79B9199578C172127F5B0F99624D129E529FEB76AA7CC` |

**Free, ES 100 %.** Inicio con formulario vacío, sin conceder ubicación. Tokio 2/64 y Kioto 2/63 (libres/con pase). Selección directa del azul con tilde y del rojo con candado en ambas ciudades, selección dorada y ficha correspondiente. La ficha de pago ocultó los datos de catálogo. En Tokio funcionaron las flechas 22 → 23 → 22 y el cierre. En Kioto, después de cerrar la ficha, los botones de 180 × 180 px se mantuvieron sobre el resumen, sin duplicados. En las capturas 400–405 el control en reposo cambió 0 píxeles de 590 950 y los cuatro toques a 6 px de los bordes cambiaron respectivamente 388 319, 388 319, 388 319 y 388 322. Evidencia 392–405.

**Error y recuperación.** Se comprobó que la cadena de prueba estuviera desactivada, los 682 paquetes consultados con acceso permitido y el UID de la beta sin compartir. Se impidió temporalmente el tráfico solo de la beta. Al abrir Osaka sin vista previa, se mostró el aviso con Reintentar, sin mapa predeterminado ni botones de zoom en el árbol (406). Tras restaurar el acceso, un toque en Reintentar cargó Osaka con 0/65 y los dos controles de zoom. Volver a Tokio recuperó 2/64 (407–408). Se verificó la restauración de la red. Esta prueba valida la presentación y recuperación del error inducido. La causa del anterior fallo espontáneo no está determinada.

**Free, EN 100 %.** Tras cambiar el idioma de la beta se reprodujo el aviso «No cities are available on the map yet» (409). No se mostró Hawái ni el zoom. Retry recuperó Tokio. Se confirmaron ambos tipos de marcador en Tokio y Kioto, las fichas 13/66 y 12/65, el candado 22, la secuencia 22 → 23 → 22 y el cierre. Osaka mostró 0/65 y al volver a Tokio se recuperó 2/64 (411–424). Se midieron dos botones de 180 × 180 px, Zoom in y Zoom out, sin duplicados. Se restauró el idioma del paquete a la lista original vacía. [El cliente](../../src/TravelCompanion.Mobile/Services/TravelCompanionApiClient.cs#L246) puede devolver nulo ante un estado HTTP no exitoso y [el almacén](../../src/TravelCompanion.Mobile/Services/FreeMapStore.cs#L103) también descarta respuestas de otro contexto. El aviso por sí solo no prueba que falten ciudades en Render. El diagnóstico de la carga intermitente queda abierto.

**V7 con PIN.** La cuenta recuperó su visita y la recomendación de Ueno en el día 1 (425). En la ficha se midieron dos controles de 180 × 180 px (x = 1227–1407, y = 401–581 y 596–776). Con el mismo recorte que en 156, la referencia estática dio 0 y los cuatro toques dieron 241 576, 241 576, 241 573 y 241 573 píxeles cambiados (426–431). Atrás devolvió a Viaje. En D3 la ficha de la cena sin dirección mostró el aviso y no expuso ningún control de zoom (432).

**A01 en 159.** Los dos controles de salud HTTPS respondieron 200. La sesión independiente de V7 confirmó revisión 6, tres actividades y la cena de D3 a las 19:00. Se agregó el sufijo temporal « QA» al título desde el editor y se pulsó Guardar cambios una vez. Otra sesión confirmó revisión 7, los mismos tres ID y una sola cena con el título editado (434–435). Tras cerrar sesión, se repitió el acceso por PIN en inglés. La recomendación conservó la dirección y sus dos controles de 180 × 180 px en inglés. En D3 se leyó el nuevo nombre (433 y 436). Se cerró sesión, se restauró el idioma y se reingresó en español. Se retiró el sufijo con un guardado deliberado (437–438). La consulta independiente confirmó revisión 8, nombre y hora originales, la misma visita y la misma recomendación. La huella de los ID permaneció igual en las tres revisiones.

**Mapa del viaje y ficha de propuesta.** En el mapa con PIN se midieron dos botones de 180 × 180 px antes y después de abrir la segunda recomendación, Marunouchi Ramen QA 04 (439–446). Se verificó el encuadre del marcador seleccionado. En el recorte de 1115 × 810 px, sin toques cambiaron 0 píxeles. En los cuatro toques cambiaron 525 830, 525 830, 525 829 y 525 829. Desde Planificar en D3 se generó una propuesta de catálogo de un día y se abrió la información de Ueno QA. El mapa de la ficha tenía dos botones de 180 × 180 px. En el recorte de 1115 × 289 px se midieron 0 píxeles cambiados en reposo y 247 708, 247 708, 247 707 y 247 707 con los cuatro toques (448–457). Atrás devolvió a las tres ideas. Se salió sin aplicarlas. La API confirmó revisión 8 y tres actividades, con los mismos ID. Los resultados cierran R2-01 a R2-05 para la configuración probada.

**V14 en 159.** Reinstalación limpia a las 15:49:21, entrada directa por PIN. Agenda de D1 con Sakura QA, D5 con llegada del tren a las 11:15 y Kamo QA, D7 y D8 en Kioto, D10 y D14 con Namba QA. D10 mostró Kawaramachi Galería QA 09 y Gion Galería QA 27 en la mañana (459–464). Otra sesión confirmó revisión 12, 59 actividades, 28 y 31 por semana, ambos trenes y las tres direcciones. Se repitió la recuperación de la agenda. La verificación cronometrada de aplicar desde D8 corresponde a 156.

**V21 en 159.** Reinstalación limpia a las 15:50:42. Desde el PIN se verificaron Sakura QA en D1, D3 y D7, Kamo QA en D8 y D14, Namba QA en D15 y Ueno QA en D18, D20 y D21. Se vio una cena fija a las 19:00 en D20 (466–475). Lectura independiente, revisión 11, 86 actividades repartidas en 28, 29 y 29, cuatro direcciones y una sola cena de D20. El ensayo de interrupción, reanudación y escritura sin red se conserva como evidencia de 156. Los registros de instalación de 159 quedaron en `r2c/clean-V7.txt`, `r2c/clean-V14.txt` y `r2c/clean-V21.txt`.

### MED-01 y MED-02 · Muestra física parcial en 159

Se alternaron D3 y D4 diez veces en cada viaje, comprobando la fecha seleccionada en cada paso y el mismo proceso al terminar. Se esperaron 2,5 s adicionales antes de leer `adb shell dumpsys meminfo com.yuku.travelcompanion.beta` al inicio y tras 5 y 10 cambios. Archivos locales `r2c/memory-v7.csv` y `r2c/memory-v21.csv`. Cada fila es una serie de un solo recorrido. En V7 se había abierto el mapa antes del ensayo. En V21 se empezó desde Viaje. Se conserva esa diferencia para evitar una comparación engañosa.

| Viaje | PSS en kB, inicio / 5 / 10 | RSS en kB, inicio / 5 / 10 | Vistas Android | Actividades Android |
|---|---|---|---|---|
| V7 | 640449 / 563211 / 571582 | 764708 / 687468 / 695868 | 660 / 847 / 877 | 1 / 1 / 1 |
| V21 | 359951 / 334282 / 353999 | 476308 / 417012 / 437256 | 593 / 649 / 945 | 1 / 1 / 1 |

Aumentó la cantidad de vistas en ambos ensayos, pero el PSS y el RSS finales quedaron por debajo del inicio. Contar vistas nativas no permite determinar cuántas páginas MAUI quedaron retenidas. Falta comparar cinco repeticiones por escenario con el mismo estado previo, tomar trazas de asignaciones y de referencias a las páginas y comprobar si la cantidad se estabiliza tras el reposo. Mantener separadas las mediciones de laboratorio y las remotas. Estas muestras no certifican tiempos de carga, solicitudes ni bytes y no permiten afirmar una fuga.

### R2-06 · Barra de navegación del SDK y APK 160

Al reabrir V21 en 159 se probó el marcador de la primera ficha de D1. La caja de 109 × 150 px no representa toda el área activa. Al tocar a 84 y 89 px del centro (721, 405) en los cuatro sentidos, apareció la barra de Google en los ocho ensayos. La barra se ocultó entre toques. Este muestreo confirma una superficie efectiva mayor que la caja declarada. No certifica el cuadrado completo de 180 × 180 px ni otros marcadores. Las acciones «Cómo llegar» y «Abrir en Google Maps» quedaban solapadas por el botón de reducir. El intervalo de la segunda acción era x = 1247–1399, y = 592–750. El botón de reducir ocupaba x = 1227–1407, y = 596–776 (476–477).

La única diferencia en fuentes de 159 a 160 está en [MapZoomControls](../../src/TravelCompanion.Mobile/Platforms/Android/MapZoomControls.cs). Se deshabilitó la barra automática de Google, manteniendo el acceso explícito a Maps en [Free](../../src/TravelCompanion.Mobile/Pages/FreeMapPage.xaml#L196), [Mapa](../../src/TravelCompanion.Mobile/Pages/MapPage.xaml#L294), [actividad](../../src/TravelCompanion.Mobile/Pages/ScheduleItemDetailPage.xaml#L147) y [recomendación](../../src/TravelCompanion.Mobile/Pages/RecommendationDetailPage.xaml#L116). Se conservan las condiciones de visibilidad y acceso de cada pantalla.

**APK 160.** Proceso de compilación de R2 en el directorio aislado `r2d`, con `ApplicationVersion=160`. Compiló con 0 errores y 210 advertencias XC0025. Mobile 1049/1049 y Shared 122/122 en Release, sin omisiones. Firma coherente con los candidatos anteriores. Reinstalación limpia de la beta a las 15:56:33, paquete y SHA-256 cotejados con el archivo local. Misma API de beta por HTTPS, sin túneles.

| Archivo en `r2d/` | SHA-256 |
|---|---|
| `TravelCompanion-beta-160.apk` | `E514237E27E7B84E9C614CE0288F038F7A4882AE8D8413AB5DC50A7651E0BC80` |
| `mobile-160.patch` | `F78F092B7B702A4DA81864FF451D93DECEE6B9B0971610819DA124F5502F1DF9` |
| `candidate-after.sha256`, 383 entradas | `DEC28AED3A22DB7799FF3A8D4B355688D8F744DC9B878D6F01E510C3D5D33B7E` |
| `resolved-packages.txt` | `1A1993974DCD9B3F8A87D760A391FD94B100BD70F03790D9840E9952B0B0A243` |

**Resultado R2-06.** En Free se volvió a probar inicio limpio, Tokio, Kioto y ambos tipos de marcador. El pin azul expuso la acción de la app para abrir Maps, el restringido la ocultó y mantuvo la ficha sin nombre (478–482). En V7 se abrió la ficha de Ueno Galería QA 09 y se tocó el marcador en (637, 405). El árbol ya no mostró las acciones automáticas detrás del zoom. Se mantuvo habilitado el botón propio para Maps y se comprobó su visibilidad al desplazar la ficha (483–491). En el recorte de 1115 × 289 px el control en reposo cambió 0 píxeles y los cuatro toques cerca de los bordes cambiaron 229 148 cada uno (485–490).

En el mapa con PIN se seleccionó Marunouchi Ramen QA 04 y se comprobaron dos controles de zoom y la acción para abrir Maps (492). La agenda mantuvo una cena de D3 a las 19:00 (493). Desde el planificador se generaron tres ideas y se abrió Ueno Galería QA 27. Tras tocar el marcador se conservaron el zoom y el botón Ver en el mapa sin barra superpuesta (494b–497). Se volvió a la propuesta y se salió sin añadir las ideas (498). Los cuatro mapas midieron 180 × 180 px por botón. Se verificó la disponibilidad de las acciones sin abrir Google Maps ni enviarle una dirección. Alcance exclusivo de R2-06 en Android.

**A01 en 160.** Salud y disponibilidad por HTTPS 200, base OK. Se repitió la edición de la cena de D3 sobre revisión 8. La primera comprobación visual tras guardar no llegó a la sección Reservas (500). Al desplazar la agenda se comprobó el título con el sufijo temporal, sin repetir el envío (499, 500b). Otra sesión confirmó revisión 9, tres actividades y una sola cena. Tras cerrar y volver a entrar por PIN en inglés se verificaron los botones Zoom in y Zoom out en la recomendación y se leyó la cena editada (501–502). Se cerró sesión, se restauró el idioma y se reingresó en español. Al retirar el sufijo y guardar (503–504), la lectura independiente confirmó revisión 10, los tres ID originales, la dirección del hotel y la cena con el título original a las 19:00. Cada edición se guardó deliberadamente una sola vez. No se crearon actividades.

**S06 en 160.** Después de V7 se inició sesión con V14 y luego V21 en la misma instalación, cerrando cada sesión desde Cuenta y sin borrar datos entre titulares. V14 mostró D1 y D10, con dos de las tres visitas de la mañana de D10 visibles sin desplazamiento y el hotel de Osaka (505–506). V21 mostró sus cuatro bases en D1, D8, D15 y D18, la cena de D20 y el último día en Tokio (507–513). Los días y títulos correspondían a cada viaje y no se observaron datos de V7 en los inicios de V14 y V21. En sesiones independientes se confirmaron revisiones 12 y 11, las mismas 59 y 86 actividades y las mismas huellas por semana. Sin datos nuevos para simular caducidad, revocación del permiso, solo lectura o un cambio entre dos viajes del mismo titular.

**Cobertura exacta de 160.** Reinstalación limpia, Free en español e inglés al 100 %, visitas de control en las cuatro pantallas con mapa, escritura y reingreso de V7 en ES/EN, V14 y V21 por PIN, aislamiento, salida de Free y lectura de V21 sin red. La comprobación de la agenda inmediatamente después de aplicar ideas corresponde a 156. Repetir el conjunto sobre el candidato que se vaya a aprobar cuando se disponga de los datos y condiciones pendientes. No se transfieren resultados nativos entre APK.

### S06 · Prueba de cambios de acceso sobre la copia reconstruida de 160

**12/12 casos de API aprobados en Release, sin omisiones.** La API conserva el SHA base. Se empleó servidor HTTP de pruebas con [almacenamiento EF en memoria](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.cs#L412) y datos sintéticos. Se verificaron los doce nombres y resultados en el TRX. Se conservó su resumen con filtro y huella en `r2d/s06-access.txt`, SHA-256 `F5905859100780EEFC6EB7D83ED27EFB140DBB23994297DB512AD48F0CBA46B4`. La copia de ejecución temporal se eliminó. No sumar estas repeticiones a los totales de CI.

| Evidencia | Resultado verificado |
|---|---|
| [Cuatro variantes del flujo beta](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.BetaIntegrity.cs#L209) | Una sesión vencida obtuvo 401 al confirmar. Pase vencido, revocado y solo lectura obtuvieron 403. No se creó reserva ni recibo de aplicación y no avanzó la revisión. El otro titular conservó el viaje y no pudo seleccionar ni aplicar en el ajeno. |
| [Cuatro variantes de un titular con dos viajes](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.MixedAccess.cs#L18) | Solo el viaje seleccionado determina catálogo y escritura. Se verificaron edición, lectura, vencimiento y revocación del borrador de demostración. |
| [Dos variantes de pérdida del pase](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.MixedAccess.cs#L66) | La sesión abierta pasó a BuilderReadOnly tras revocación o vencimiento. Guardar devolvió 403 y no se insertaron reservas del viaje. |
| [Reingreso a otro viaje](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.MixedAccess.cs#L88) | Una prueba de edición posterior en otro viaje del titular no rehabilitó el borrador anterior. |
| [Vencimiento de la demo Free](../../tests/TravelCompanion.Api.Tests/FreeBuilderTrialTests.cs#L132) | El primer guardado inició la ventana de media hora. Se adelantó el vencimiento del registro de laboratorio y un segundo guardado obtuvo 402 y estado ReadOnly. Es una simulación del vencimiento. |

```powershell
$proj = 'tests/TravelCompanion.Api.Tests/TravelCompanion.Api.Tests.csproj'
$filter = 'FullyQualifiedName~FreeBuilderTrialTests.Beta_account_switch_and_access_loss_block_writes_and_proposal_confirmation|FullyQualifiedName~FreeBuilderTrialTests.Mixed_account_|FullyQualifiedName~FreeBuilderTrialTests.First_setup_save_starts_timer_and_expired_editing_requires_upgrade'
dotnet restore $proj --source "$HOME/.nuget/packages" -p:NuGetAudit=false --disable-build-servers --verbosity minimal
dotnet test $proj --no-restore -c Release --filter $filter --logger 'trx;LogFileName=access.trx' --results-directory results --disable-build-servers --verbosity minimal
```

En `r2d/mobile-final.trx` también se verificaron los casos de [confirmación posterior al cierre](../../tests/TravelCompanion.Mobile.Tests/DayPlannerViewModelTests.cs#L193), [cambio de contexto durante la recarga del mapa](../../tests/TravelCompanion.Mobile.Tests/FreeMapViewModelTests.cs#L183), [reingreso del mismo titular](../../tests/TravelCompanion.Mobile.Tests/FreeMapStoreTests.cs#L162), [selección de viaje](../../tests/TravelCompanion.Mobile.Tests/AccountViewModelContextTests.cs#L55) y [restricción por vencimiento ya conocido](../../tests/TravelCompanion.Mobile.Tests/AuthSessionAtomicTests.cs#L257). Forman parte de las 1049 pruebas móviles.

**Límite nativo.** El mapa Free es anónimo. La [demo temporal](../../render.beta.yaml#L37) permite observar solo lectura 30 minutos después de [iniciar la edición](../../src/TravelCompanion.Api/Services/FreeTrialAccessService.cs#L76) en un borrador de prueba independiente. Esto consume esa ventana de edición. La conversión de un [pase activo a solo lectura](../../src/TravelCompanion.Api/Services/UserSessionService.cs#L97) requiere un cambio de permiso con la sesión abierta. El ensayo HTTP no certifica la interfaz ni la caché del teléfono. No se cambiaron los permisos de los viajes remotos ni el reloj del dispositivo.

### Pruebas complementarias del APK 160

**S01 y S02.** Con ubicación denegada y escala al 100 % en inglés se revisaron las fichas gratuitas 13/66 y 12/65 en Tokio y Kioto. En ambas ciudades se tocó también el pin con pase, con candado, nombre oculto y selección dorada. Se ejercitaron las flechas 22 → 23 → 22, cierre, paso a Osaka (0 gratuitos, 65 con pase), retorno a Tokio y salida por Change PIN (516–530). Se midieron dos botones de zoom de 180 × 180 px. Se quitó la preferencia temporal en-US y se verificó la vuelta al español. El primer control en 160 en español está en 478–482.

En español se abrieron cinco sesiones Free y se volvió al inicio mediante Cambiar PIN en el mismo proceso (531–541). La opción de itinerario indicaba 30 minutos. Se probó doble toque en las salidas 1, 3 y 5. Con el tráfico de la beta denegado en la primera, Atrás y reapertura mantuvieron visible el acceso. No reapareció una agenda privada. La oferta de 30 minutos no acredita el vencimiento del plazo. La [lista vacía y el reintento](../../tests/TravelCompanion.Mobile.Tests/FreeMapViewModelTests.cs#L264) se comprobaron en lógica, en ES y EN.

**S05.** En esta instalación V21 aún no estaba disponible sin conexión. Tras descargarlo, con tráfico denegado solo a la beta, se reanudó desde segundo plano. Las bases coincidieron en D1 y D7 (Sakura), D8 y D14 (Kamo), D15 (Namba), D18 y D21 (Ueno). D7 y D14 no se habían visitado en esta instalación. Se comprobó el corte al llegar a cada fecha y la restitución del acceso al finalizar (542–549). Una sesión independiente confirmó revisión 11, 86 actividades, las mismas huellas semanales y la cena D20 a las 19:00. La interrupción durante la descarga y el reintento de escritura se ensayaron en 156.

**S04 y S08.** Tras cerrar V21, V14 abrió D1. D10 mostró Namba QA y, al desplazar la lista, se comprobaron las tres visitas de la mañana de Kioto, Kawaramachi QA 09, Gion QA 27 y Kawaramachi QA 27 (550–552). Lectura independiente con revisión 12, 59 actividades, ambas huellas semanales sin cambios y tren D10 de 15:00 a 15:40. En Calendario del viaje se comprobó la lista, la zona Asia/Tokyo y el desplazamiento con la acción inferior visible (553–554). Sin importar, exportar ni compartir. En la búsqueda se usó el teclado, se verificó la conservación de 130 caracteres, el estado sin coincidencias, el borrado y la búsqueda de Gion con un resultado correcto. Al confirmar reaparecieron los filtros (555–557). Este control de texto largo cubre el campo desplazable. La agenda, las fichas con imágenes y los títulos largos requieren sus propias comprobaciones.

**S07.** En `r2d/mobile-final.trx` pasaron de nuevo [pérdida de respuesta con reinicio](../../tests/TravelCompanion.Mobile.Tests/DayPlannerViewModelTests.cs#L259) y [conflicto o acceso denegado con selección conservada](../../tests/TravelCompanion.Mobile.Tests/DayPlannerViewModelTests.cs#L566). Los ensayos de persistencia del control inicial se distinguen de estas pruebas móviles.

Al devolver el Samsung al titular se verificaron la pantalla de acceso, la red permitida, el idioma original y el SHA-256 de 160. El inventario acumulado hasta 557 contiene 577 PNG. SHA-256 de `r2d/screenshots-final.sha256` `85D89D4E064762DDCC6D9000D36B5E0ADA06FFF884C7D0909E2EAD07F8958FD4`.

## R3 · Borrado de la búsqueda en Android

**Fallo físico en 160.** En V14, Buscar en mi viaje mostró un botón Borrar consulta de 165 × 176 px, de (1155, 389) a (1320, 565). Los toques a derecha e izquierda en x = 1325 y 1152, y los de arriba y abajo en y = 386 y 569, conservaron la búsqueda. Dentro del botón se borró. El ancho entre los límites comprobados era inferior a 180 px, objetivo de 48 dp con densidad 600. El campo también tenía 176 px de alto.

**Cambio.** La [página de búsqueda](../../src/TravelCompanion.Mobile/Pages/TripSearchPage.cs#L35) configura los [controles de Android](../../src/TravelCompanion.Mobile/Platforms/Android/TripSearchTargets.cs) al conectar el controlador. Mantiene el botón y la lógica de AppCompat. El primer ajuste en 161 elevó el ancho a 180 px pero dejó 176 de alto (558–559). Se quitó el espacio vertical que AppCompat reserva dentro de la fila. El cambio está limitado a esa página.

**Resultado de 162.** Se aplicaron los comandos de R1 con configuración Release y códigos 161 y 162. Ambos compilaron con cero errores y 210 advertencias XC0025. Pasaron 16 pruebas enfocadas de búsqueda incluidas en las 1049 de Mobile y 122 de Shared por versión. Se verificaron firma, URL, ausencia de ambos receptores, hash del APK y estado de acceso. Se instaló cada actualización con `adb -d install -r`, conservando los datos de la beta. En 162 se repitió la búsqueda de 130 caracteres en español. Se midió Borrar consulta de (1140, 389) a (1320, 569) y el campo de (270, 389) a (1140, 569). Los toques en (1141, 390) y (1318, 567) borraron consultas distintas. Al confirmar Gion reaparecieron los filtros. Se abrió la única coincidencia de D10 y se volvió a la agenda de D1 (560–566). Se cerró sesión. Al intentar iniciar la repetición en inglés la beta ya no estaba en primer plano, por lo que se detuvieron las interacciones. Idioma de la app sin preferencia explícita. El caso EN quedó pendiente en 162 y se verificó en 164 (R6-06).

| Evidencia local | SHA-256 |
|---|---|
| `r3/TravelCompanion-beta-161.apk` | `B1485738C964753763CE5675213C800208A24D4EC90991CFE5E184DBF836C34E` |
| `r3b/TravelCompanion-beta-162.apk` | `719EAD38D9F3B3F1D6E099C021238B1255A6BB300F620DF15184FF82C032FAA8` |
| `r3b/mobile-162.patch` | `3ADFB9311F12650DFD3A606411DBF72A9700C868997716B7E51BE77864B2394C` |
| `r3b/candidate-after.sha256` | `21422CDC24BC598A4644280EFDBD8827923832E0BA98FE40B48FC30F7EE03037` |
| `r3b/eol-162.json` | `B62B7C0B0938E19F4844767013A35B2637313849CD907BA7FD0D235D18DF7DD8` |

Se reprodujeron los 384 archivos de cada candidato y las cuatro pruebas modificadas con el procedimiento de A05, ajustando directorio, versión, huella de metadatos y recuento. El grafo de paquetes coincidió con 160. Las pruebas físicas anteriores conservan sus propios APK. El perfil posterior de [TestFlight con la API principal](testflight-main.md) no forma parte de estos APK ni acredita M11-00.

<details>
<summary>Prueba de regresión de R3 con el campo de búsqueda activo y texto escrito</summary>

En el Samsung a 600 dpi, en Buscar en mi viaje, comprobar las coordenadas del control de borrar y del campo, sin imprimir el contenido del árbol. Repetir con una consulta distinta y el extremo opuesto. La comprobación no acciona el dispositivo.

```powershell
$raw = (adb -d exec-out uiautomator dump /dev/tty) -join ''
[xml]$tree = $raw.Substring($raw.IndexOf('<?xml'), $raw.LastIndexOf('</hierarchy>') + 12 - $raw.IndexOf('<?xml'))
foreach ($id in 'search_close_btn','search_src_text') {
    $nodes = $tree.SelectNodes("//node[@package='com.yuku.travelcompanion.beta' and @resource-id='com.yuku.travelcompanion.beta:id/$id']")
    if ($nodes.Count -ne 1) { throw "Falta $id" }
    $xy = [regex]::Matches($nodes[0].bounds, '\d+') | ForEach-Object { [int]$_.Value }
    if ($xy[2]-$xy[0] -lt 180 -or $xy[3]-$xy[1] -lt 180) { throw "Objetivo menor a 48 dp en $id" }
}
```

</details>

## A04 · Ficha para la sesión independiente

**Pendiente.** Se necesita una persona ajena al desarrollo, un equipo de prueba con el instalador autorizado y una identidad sintética nueva para V7. Entregar el PIN en privado, sin anotarlo aquí ni en capturas. No reutilizar el V7 ya configurado ni borrar sus datos. El operador registra el equipo, fecha, huella del instalador, servidor y condiciones de red. La persona recibe únicamente las metas.

> Instalá la beta y explorá la parte gratuita. Con tu acceso de prueba prepará siete días en Tokio, elegí las fechas y el hotel, agregá una visita y aceptá una idea sugerida. Después mostrá cómo consultarías tu agenda durante un corte de conexión.

| Tarea observada | Resultado sin guía | Ayuda, abandono o comentario |
|---|---|---|
| Instalar y explorar Free | Pendiente | — |
| Acceder con PIN | Pendiente | — |
| Definir fechas y hotel | Pendiente | — |
| Agregar visita y aceptar una idea | Pendiente | — |
| Encontrar la agenda sin red con la sesión vigente | Pendiente | — |

Si una tarea requiere ayuda, documentar el obstáculo, corregir y repetir. Las pruebas realizadas por desarrollo no acreditan FIN-02.

## A05 · Decisión provisional y condiciones de cierre

### Evidencia de publicación y omisiones

Volví a abrir los tres TRX de la ejecución 50476990186. API 788 aprobadas y una sin ejecutar, Mobile 1.042 aprobadas y Shared 122 aprobadas. La [única omisión](../../tests/TravelCompanion.Api.Tests/YukuTripEndpointTests.cs#L149) requiere una exportación privada de noviembre. Está fuera de la beta sintética y queda sin certificar. El TRX de API sí incluye las cuatro variantes de BetaJourneys, revocación y solo lectura. Las ejecuciones locales que se repiten en CI no se suman.

El archivo local `artifacts/beta06/release-50476990186.zip` tiene SHA-256 `7C46A9233F3399693BD61EC28D3FE50E52B43B9567891909BA51661CE7B382E5`, coincidente con el registrado para [validated-release](https://github.com/JuanBZ92/TravelCompanion/actions/runs/50476990186/artifacts/17305792944). Se cotejaron los bytes de la DLL de API, el manifiesto y el SQL con la extracción. La DLL identifica el SHA de Render. El manifiesto declara la misma revisión, rama `refs/heads/codex/beta-https`, ejecución e intento 1. Se aplicó la [sustitución de Azure por GitHub Actions](beta-github-render.md). Los cambios y APK 156 a 160 siguen siendo locales.

| APK 1.0 | Tamaño en bytes | Origen de la verificación | Instalación |
|---|---:|---|---|
| 155 | 41.680.431 | Fuente base, `after-mobile.sha256`, mismo certificado que 156 | SHA-256 de `base.apk` vuelto a verificar en Samsung arm64-v8a |
| 156 | 41.680.431 | Fuente base + R1, `r1/candidate-after.sha256`. Firma verificada | Instalado por actualización y luego desde cero. SHA-256 de `base.apk` igual al archivo preservado |
| 157 | 41.692.719 | R2, `r2/candidate-after.sha256` | Instalación limpia y huella verificada. Descartado por R2-04. |
| 158 | 41.692.719 | R2, `r2b/candidate-after.sha256` | Instalación limpia y huella verificada. Descartado por R2-05. |
| 159 | 41.692.719 | R2, `r2c/candidate-after.sha256` | Tres instalaciones limpias y huellas verificadas. Sustituido por R2-06. |
| 160 | 41.692.719 | R2, `r2d/candidate-after.sha256` | Instalación limpia y huella verificada. Sustituido por R3. |
| 161 | 41.692.719 | R3, `r3/candidate-after.sha256` | Actualización. Sustituido por 162. |
| 162 | 41.696.815 | R3, `r3b/candidate-after.sha256` | Actualización. Huella de la versión instalada confirmada en R4 y R5. |
| 163 | 41.709.103 | R5, `r5/candidate-after.sha256`. Firma verificada. | Intermedio, sin instalar. |
| 164 | 41.709.103 | R5, `r5b/candidate-after.sha256`. Firma y reconstrucción verificadas. | Actualización sobre 162. Firma y huella comprobadas en el Samsung. |
| 165 | 41.713.199 | R7, `r7/candidate-after.sha256`. Firma y reconstrucción verificadas. | Actualización sobre 164. Huella, mapa y escritura con reingreso en el Samsung. |
| 166 | 41.717.295 | R8, `r8b/candidate-after.sha256`. Firma y reconstrucción verificadas. | Arranque de `.beta` en emulador. El Samsung sigue con 165. |
| 167 | 41.717.295 | R8, `r8c/candidate-after.sha256`. Firma y reconstrucción verificadas. | Descartado tras la caída en `.review` al cancelar la edición con sesión caducada. |
| 168 | 41.721.391 | R8, `r8d/candidate-after.sha256`. Firma y reconstrucción verificadas. | Arranque de `.beta` en emulador. R10 verificó la actualización de 165, huella, mapa y viajes por HTTPS en Samsung. |
| 169 | 41.725.487 | R12, `r12/candidate-after.sha256`. Firma y reconstrucción verificadas. | APK de beta probado en emulador. Pendiente en Samsung. |

Android Build Tools 36.0.0. `dotnet workload list` informa manifiestos 10.0.400-manifests.a3b2712e sin enumerar cargas instaladas. Está presente el paquete Microsoft.Android.Sdk.Windows 36.1.69. Los APK usan SDK mínimo 23, destino 36, ABI arm64-v8a y x86_64, 106 bibliotecas AOT arm64 y tráfico sin cifrar deshabilitado. Los registros de compilación de 156 y 159 incluyen optimización por recorte.

**Recordatorios.** Los [permisos declarados](../../src/TravelCompanion.Mobile/Platforms/Android/AndroidManifest.xml#L8) incluyen notificaciones, reinicio y alarmas. En los APK 155 a 162, `aapt dump xmltree` confirma la ausencia de ReservationAlarmReceiver y ReservationBootReceiver. El receptor de transporte de Google es de otra biblioteca. El [perfil de beta](../../src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj#L72) excluye la implementación de Android y [registra el servicio inactivo](../../src/TravelCompanion.Mobile/MauiProgram.cs#L163). En el teléfono se comprobó que POST_NOTIFICATIONS seguía denegado. No se habilitaron avisos.

### A05 · Recuperación de la base de prueba y de las fuentes

**Datos iniciales.** Se restauró la copia posterior a la migración del 19 de diciembre, anterior a las altas de esta prueba. Se utilizó el verificador local `artifacts/beta06/Test-BackupRestore.ps1` con `-ExpectBeta` en PostgreSQL 17 temporal, solo loopback, TLS con verificación completa y autenticación SCRAM. Se comprobó que el script era idéntico al preservado junto a la copia. Se agregaron en memoria consultas de recuento al verificador. La adaptación del esquema temporal excluyó 509 instrucciones de metadatos `pg_attver`. El archivo de respaldo mantuvo su huella y se confirmó la eliminación del clúster temporal.

- Resultado de la segunda restauración. Cuatro titulares distintos, cuatro permisos Builder activos con PIN configurado, sin viaje asignado, sin revocación y sin fecha de caducidad. Cero viajes de esos titulares, cero reservas, propuestas y sesiones. Tokio, Kioto y Osaka habilitadas. Última migración `20261217183000_AddReservationTransferAndCreationHash`.
- El primer intento restauró los datos y falló en una consulta adicional que buscaba una tabla de recomendaciones inexistente. Se confirmó la limpieza de ese intento. La [base relacional excluye el catálogo](../../src/TravelCompanion.Api/Data/TravelCompanionDbContext.cs#L137). La [fuente interna](../../src/TravelCompanion.Api/Services/InternalTestProviders.cs#L16) utiliza el [catálogo sintético](../../src/TravelCompanion.Api/Services/InternalBetaCatalog.cs#L18) del mismo SHA. La verificación corregida consulta propuestas y comprueba el origen de catálogo por separado.
- La copia sirve para preparar una **instancia aislada en blanco** con sus credenciales en custodia. No incluye los viajes ni las revisiones obtenidas después. No se restauró sobre Render, no se cambió su lista de acceso y no se copió ningún respaldo al repositorio. La [siembra remota](../../src/TravelCompanion.Api/Data/InternalBetaAccounts.cs#L51) preserva los cuatro accesos existentes. Reejecutarla no vacía sus viajes. Para repetir altas remotas hacen falta un entorno autorizado y datos independientes, preservando la beta actual.

**Reproducción de fuentes.** `git archive` con la configuración de Windows produjo CRLF y la comprobación inicial de `git apply` rechazó el parche. Se verificó la restauración en una carpeta temporal con finales LF explícitos. El primer cotejo dio 179 archivos idénticos, 166 con diferencia solo de CRLF y 38 con finales mixtos. Ninguna otra diferencia. Se preservó en `r2d/eol-160.json` el patrón de finales de línea y la huella de las cuatro pruebas modificadas. El segundo ensayo, independiente de las fuentes del directorio de trabajo, reconstruyó exactamente 383/383 insumos del manifiesto y 4/4 archivos de pruebas. Este ensayo corresponde a 160 antes de la integración. R4 compara 162 con la rama principal posterior. La reconstrucción acredita las fuentes del APK preservado, sin afirmar que una nueva firma genere los mismos bytes.

<details>
<summary>Verificación local ejecutada desde la raíz con Python 3, Git y los artefactos conservados</summary>

```python
from pathlib import Path
import hashlib, io, json, subprocess, tempfile, zipfile

ev = Path("artifacts/beta06/physical/m11-00/r2d").resolve()
sha = lambda b: hashlib.sha256(b).hexdigest().upper()
record = (ev / "eol-160.json").read_bytes()
assert sha(record) == "EB3C5E702AE1580623ED89A89D8821C99A1A1DC8F7AEBF7F78DCFA83F00C5931"
meta = json.loads(record)
patch = ev / "mobile-160.patch"
manifest = ev / "candidate-after.sha256"
assert sha(patch.read_bytes()) == meta["patch"]
assert sha(manifest.read_bytes()) == meta["manifest"]
files = {s[66:]: s[:64] for s in manifest.read_text(encoding="utf-8-sig").splitlines()}
assert len(files) == 383
files.update(meta["additionalChecks"])
archive = subprocess.check_output(["git", "-c", "core.autocrlf=false", "-c", "core.eol=lf",
    "archive", "--format=zip", meta["base"], "src", "tests", ".gitattributes",
    "global.json", "Directory.Build.props", "TravelCompanion.sln"])
with tempfile.TemporaryDirectory(prefix="m11-check-") as tmp:
    lab = Path(tmp)
    with zipfile.ZipFile(io.BytesIO(archive)) as src:
        src.extractall(lab)
    for check in (["--check"], []):
        subprocess.run(["git", "-c", "core.autocrlf=false", "apply", "--no-index",
                        *check, str(patch)], cwd=lab, check=True)
    for name, mode in meta["crlfExceptLfLines"].items():
        assert name in files
        f = lab / name
        lines = f.read_bytes().split(b"\n")
        lf = set() if mode == "CRLF" else set(mode)
        for i in range(len(lines) - 1):
            if i + 1 not in lf:
                lines[i] += b"\r"
        f.write_bytes(b"\n".join(lines))
    for name, expected in files.items():
        assert sha((lab / name).read_bytes()) == expected, name
    print(len(files), "archivos verificados")
```

</details>

### Cotejo de los 36 controles de la beta

Lectura conjunta de [criterios](../../PLAN_MEJORAS_04.md) y [verificación anterior](../../VERIFICACION_04.md). La columna central distingue la ejecución de M11-00 de los antecedentes de laboratorio. Una comprobación de 155 solo acredita esa versión. La última columna delimita lo que falta para cerrar esta beta.

| ID | Evidencia actual o antecedente | Límite o repetición necesaria |
|---|---|---|
| ENT-01 | El perfil de laboratorio y su loopback se ensayaron en la ronda 04. Aquí se usó HTTPS con datos sintéticos. | Conservar separados los perfiles. |
| ENT-02 | Free sin identidad y cuatro titulares Builder verificados simultáneamente. Revocación de sesión por cierre en HTTPS. | Ningún alias remoto en solo lectura o con acceso vencido. |
| ENT-03 | Fechas y hoteles en A03. Catálogos de Osaka con y sin oferta en HTTP. | El remoto solo tiene el conjunto con oferta. |
| ENT-04 | Referencia local en la ronda 04. Antes y después de R1 se identifican con manifiestos. | Faltan medidas comparables en HTTPS. |
| MAP-01 | Pasa en 164, 165 y 168. R6-02, R7-04 y R10-02. 16 toques directos y sus fichas en cada uno. | Tokio y Kioto, ES y EN, 100 % y 150 %. R11 detectó un fallo al estrenar el 168 en dos AVD. R12 verificó el encuadre del 169 en dos AVD nuevos. Falta repetir en Samsung. |
| MAP-02 | R6-03 y R7-04. Flechas, cierre, cambio, doble toque, salida sin red, recuperación de Osaka y cinco salidas consecutivas sin reiniciar. R10-03 repitió las cinco salidas, el cambio de ciudad, la prioridad y las flechas en 168. R10-01 recuperó Free desde el error inicial. | Estado vacío y recuperación en ES/EN, R8-01. En 169 se revisaron las tres ciudades y la conservación del zoom en emulador. Repetir la salida y el resto de la matriz en el teléfono. |
| LOC-01 | Permisos denegados durante los viajes, sin nueva petición automática observada. | Reanudación y arranque probados en 156. |
| LOC-02 | Solicitud explícita y recuperación ensayadas en emulador en 04. | Sin cambios de permiso en el teléfono del titular. |
| BUS-01 | Selección de hoteles del catálogo en A03. Antecedentes de fallo de catálogo en 04. | No se provocó caída del proveedor remoto. |
| BUS-02 | Dirección manual V7. Proveedor simulado en 04. | Validación de selección externa limitada al doble. |
| BUS-03 | BetaJourneys confirmado en cuatro variantes, cero llamadas a Places. | Aplicación de la idea de D10 verificada en 156. |
| BUS-04 | Fuera de alcance de esta beta sin gasto. | Antes de ofrecer Places real. |
| TRA-01 | Trenes V14 y V21. Ambas llegadas de V14 editadas y restauradas en la instalación limpia. | Relectura HTTPS y copia sin red. |
| TRA-02 | Ciudades antes y después de los trenes en V14. Caso vacío en laboratorio. | Conservar el control al repetir D10. |
| TRA-03 | Cambio de llegada con los mismos ID en V14. Quitado en pruebas de 04. | Sin ensayo de eliminación en el Samsung. |
| UX-01 | Pasa en 156. Ficha de cena sin dirección y recomendación con dirección en ES y EN. | Dos pruebas de recursos y accesibilidad aprobadas en ScheduleItemDetailTests. |
| UX-02 | S08 parcial. R10 verificó teclado, búsqueda, reanudación y áreas táctiles de dos marcadores en 168. R11 y R12 compararon iconos, descripción y dimensiones de cuatro acciones de la ficha. Archivo / File cabe en una línea en ambos idiomas al 100 % y 150 % en 169. | Repetir el detalle en Samsung y revisar las cargas recuperables de Free y V14. Sin galería personal ni TalkBack. |
| VIA-01 | Altas de los tres viajes en 155. En 156, recuperación por PIN en tres instalaciones limpias. | Las altas originales ya existían en el servidor al reinstalar. |
| VIA-02 | V7 en 155, 156 y 164. Una idea y tres actividades tras reingreso. | En 164 se descartó la propuesta. Se reprodujo el texto de cercanía desactualizado tras reemplazar la primera idea. En 168 se generaron 27 ideas y se descartó la propuesta sin alterar la agenda. |
| VIA-03 | V14 conservó la primera semana. R1 falló en 155 y pasó en 156. | D7/8, ambas llegadas y actividad de D10 verificadas tras reinstalar. Relectura D7/8 y D10 en 164 y 168. En 168 se recuperó la primera carga con Reintentar. |
| VIA-04 | V21, tres ventanas, cuatro bases y 86 actividades. | Relectura limpia en 156. Las semanas se generaron en 155. R10-06 releyó las cuatro bases y las transiciones en 168. |
| VIA-05 | Horarios, bases, huecos y selección de catálogo en BetaJourneys. | Sin concluir viabilidad geográfica a partir de datos sintéticos. |
| INT-01 | S07 PostgreSQL y doble toque A01. | Pérdida del acuse en laboratorio. |
| INT-02 | S07 cambió un tren desde otra sesión y rechazó la versión obsoleta. | No inyectar fallos en Render. |
| INT-03 | La última copia de V21 siguió disponible al fallar la actualización. En 164 y 168 se verificaron D7/8, D14/15, D18, D20 y D21 sin red y se volvió a descargar en D20. | Reanudación con sesión válida. En R8-05 se cortó la respuesta durante la transferencia de V7 y V21. Se comprobó recuperación y reintento en Android de laboratorio. |
| INT-04 | Pasa en 155, 156, 164 y 168. En 164, revisión 11 durante el corte, 12 al reintentar y 13 al restituir el título. En 168, 13 → 14 → 15, R10-06. | Un solo cambio efectivo por guardado y los 86 ID conservados. |
| INT-05 | Cambio de titulares en 155, 156, 160, 164 y 168. Dos cierres de Control seguidos de 401 y lectura 200 de V7, V14 y V21. En R10-07 los tres cierres auxiliares devolvieron 204 y las relecturas 401. S06 incluye 12 casos de API sobre las fuentes reconstruidas y las regresiones móviles de R5. | R8 comprobó restricciones de acceso y la cancelación de una lectura de V21 al salir y pasar a V7. R9 verificó en la lógica del cliente respuestas entregadas tras los cambios de titular, viaje y sesión. La entrega tardía y el cambio entre viajes del mismo titular no se comprobaron en pantalla. |
| MED-01 | Cinco muestras locales por escenario registradas en 04. | No hay cinco muestras remotas equivalentes. |
| MED-02 | En 159 se midieron memoria, vistas y actividades en V7 y V21 durante diez cambios de día. | Falta una traza de retención con ciclos repetidos en condiciones equivalentes. |
| REL-01 | Origen, perfil de beta, firma y manifiestos verificados hasta 169. | 168 en Samsung, 169 en emulador. En R10 la huella instalada coincidió con R8d y en R12 con el candidato 169. |
| REL-02 | CI de la base, CI posterior de main y pruebas locales de R5, R7, R8, R9 y R12. | La CI de main no incluye los cambios locales de 169. |
| REL-03 | Manifiesto, SQL y DLL de la API desplegada cotejados con GitHub Actions. | Solo acredita el SHA remoto. |
| REL-04 | Salud, base, escritura única y reingreso en 155, 156, 159, 160, 164, 165 y 168. Respaldo y retorno en el registro local de Render. | R6-05, R6-09, R7-05 y R10-05 sobre la beta HTTPS. |
| FIN-01 | Instalaciones limpias de 156 y 159, firma y SHA comprobados. Recuperación por PIN en ambos. Las comprobaciones sin red por viaje corresponden a 156. En 164 y 168 se probó V21 sin red sobre una actualización. | Repetir las altas completas de cada viaje con estados remotos nuevos en el candidato definitivo. |
| FIN-02 | Ficha A04 preparada. | Diferida a pedido del titular. |
| FIN-03 | Esta matriz identifica los 36 controles y la omisión de CI. | Repetir la revisión de evidencias después del ensayo final. |

### Decisión

**M11-00 sigue abierto.** El Samsung conserva el 168. El 169 queda como candidato de prueba tras R12, sin aprobación física. Las altas remotas de A03, las condiciones pendientes de S06 y S08, la sesión de A04 y la revisión final de A05 siguen pendientes. Se conservan ambos APK y su evidencia. La CI de main no cubre los cambios locales de 169. No iniciar M11-01.

| Responsable o requisito | Próxima verificación |
|---|---|
| Titular del Samsung | Equipo devuelto en el acceso con 168, R10-07. Coordinar una nueva ventana con YUKU en primer plano para validar el 169 por actualización. Para las altas desde cero se necesitan además los estados remotos nuevos. |
| Desarrollo, R1 y A01 | R1 comprobada en 156 con V14 y relectura en 159. A01 repetida en 159, 160, 164, 165 y 168 con V7 y los tres ID conservados. |
| Desarrollo, A02 y S08 | Repetir con el 169 el mapa Free y el detalle de V14, incluidos arranque, zoom, cambio de ciudad, controles y texto ampliado. Acotar la carga inicial de Free y el aviso genérico de V14 si reaparecen. Mantener la exclusión de TalkBack. |
| Entorno de pruebas, A03 | Preparar tres altas independientes. La [siembra](../../src/TravelCompanion.Api/Data/InternalBetaAccounts.cs#L47) reconoce los titulares existentes y no crea viajes en blanco para ellos. Usar una instancia HTTPS autorizada y aislada con la misma API y una base inicial. Si cambia el origen, firmar y validar otro APK según el [procedimiento](beta-https-render.md). No restaurar sobre la beta en uso. Reservar otro V7 para A04. |
| Persona externa, A04 | Diferida por pedido del titular. Se conserva la ficha de observación para otra ronda. |
| Desarrollo, A05 | Reexaminar los controles y omisiones de [VERIFICACION_04](../../VERIFICACION_04.md) con la versión definitiva. Archivar evidencia y etiquetar una referencia solo cuando pase. La base gratuita de Render vence el **18 de enero de 2027** según el registro del entorno. Preservar evidencia antes de esa fecha o repetir con una base nueva. |

En el primer cierre de 160 se verificaron APK 160, inicio de sesión visible, idioma de la beta restituido, ajustes de pantalla originales, ubicación y notificaciones denegadas, cero túneles, cadena de red desactivada y permiso de red restaurado para la beta. El inventario `r2d/screenshots.sha256` reúne 534 capturas locales de la sesión. Su SHA-256 es `DB18089C7082A74CD4A7CC123B645BC4463CD949B2F3F3758550F53C868E2976`. Se verificaron el parche de código, los enlaces locales del informe, el estado de Git y `git diff --check`. Sin cambios en el índice, el backend o el despliegue. Los archivos ajenos al control se conservaron. No se generó un commit.
