# MAUI 11 después de validar la beta 10

Plan del 19 de diciembre de 2026 · TravelCompanion · **En espera de la validación física de la beta actual**.

La decisión propuesta es migrar solo el cliente cuando tengamos una referencia que funcione en el Samsung. Compararemos **A, la beta validada con MAUI 10**, con **B, el mismo producto con MAUI 11**, sobre la misma API .NET 10. Seguimos en pruebas internas con datos sintéticos, sin usuarios reales, ventas, envíos ni consumo de servicios de pago. Este plan todavía no aporta resultados A/B.

## 1. Cuándo empezar

Reservar el primer trimestre de 2027, condicionado al cierre de M11-00. [El soporte de MAUI 10 termina el 11 de mayo de 2027 y el de MAUI 11 el 9 de mayo de 2028](https://dotnet.microsoft.com/en-us/platform/support/policy/maui). [El soporte de .NET 10 LTS llega al 14 de noviembre de 2028](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core). Revisar el calendario en marzo si todavía hay bloqueos. Evitar que venza el soporte móvil sin una decisión explícita.

**Referencia disponible.** La [CI del candidato](https://github.com/JuanBZ92/TravelCompanion/actions/runs/50476990186) pasó para `9b4849baf6b65674b5adb9f5c6e6b35d1c097d24`. La evidencia local `artifacts/beta06/RESULTADOS.md` registra API y PostgreSQL operativos, una escritura de control recuperada por HTTPS y el APK 1.0 (155) instalado en el Samsung SM-S948B, Android 17. El equipo estaba bloqueado. Falta interactuar con la app. El SHA-256 del APK instalado entonces fue `8F41D549468283AB8F96026B6A0EC26799069BE8EFCEC1114F136069CA181C7C`. Reconfirmarlo antes de usarlo.

**Dependencia con fecha.** La base gratuita de la beta figura con vencimiento el **18 de enero de 2027**. Antes de esa fecha, preservar los datos sintéticos necesarios y comprobar la restauración aislada. Antes de cada serie verificar disponibilidad, SHA servido, catálogo y revisión de datos. Si hay que reconstruir el entorno, hacerlo con autorización y volver a medir A y B en el mismo entorno. Mantener el servicio original fuera de la prueba.

## 2. Orden de ejecución y criterios

Cada fila de los cuadros de control es verificable por separado. Al iniciar, versionar esta lista siguiendo [el procedimiento del repositorio](../plan-completion.md). Mantener por ID las columnas `implementación / automática / nativa / evidencia / bloqueo`. Estado inicial de la migración en todas las filas **pendiente**. Registrar aparte cada ejecución A y B, marcar lo inaplicable con motivo e invalidar las pruebas afectadas por cambios de código, artefacto o entorno. El validador del plan de uso diario cubre otro alcance.

### M11-00 · P0 · Cerrar la beta actual, antes de cambiar el SDK

Usar [la beta de GitHub y Render](beta-github-render.md), [los criterios de beta interna](../../PLAN_MEJORAS_04.md) y [los pines Free](free-map-pins.md). Si aparece un defecto en A, corregirlo y repetir lo afectado en 10. Conservar como referencia el último candidato aprobado, aunque cambie el SHA anterior.

| ID | Flujo y condición de salida | Evidencia requerida |
|---|---|---|
| A01 | GH-07 / REL-04. Instalar el APK firmado, abrir por HTTPS sin túnel, leer, escribir, volver a iniciar sesión y recuperar una sola escritura. | Identidad de app y servidor, salud y disponibilidad 200, base OK y revisión antes/después. |
| A02 | GH-08 / MAP-01/02. Completar S01–S02 en el teléfono del titular. | Cartografía visible y toques reales en las cuatro combinaciones de idioma y tamaño. Falta el desbloqueo manual del Samsung. |
| A03 | FIN-01. Completar V7, V14 y V21 desde estados limpios e independientes en remoto. Verificar S03–S08 en los entornos indicados. | Una ficha por viaje, con resultado funcional y recuperación en otra sesión. El control HTTP previo no cubre estos viajes. |
| A04 | FIN-02. Una persona ajena al desarrollo instala, explora Free y completa V7 con PIN, hotel, visita, idea aceptada y agenda sin red. | Observación supervisada sin indicar la navegación. Registrar ayudas y repetir si fueron necesarias. Requiere probador. |
| A05 | FIN-03. Cerrar todos los controles aplicables de la beta interna, incluidas omisiones y revisión de evidencia. | Decisión explícita, APK recuperable, firma comprobada, manifiesto de fuentes, versiones de herramientas, SHA de API y datos reproducibles. |

### M11-01 · P0 · Aislar el SDK y comprobar compatibilidad

Abrir una rama `codex/maui-net11` desde A una vez aprobado A05. Guardar A intacta. Usar directorios de compilación limpios e independientes para A y B, incluidos `bin` y `obj` de Shared. Registrar versiones resueltas y dependencias transitivas. Si se actualiza el parche de MAUI 10, reconstruir y revalidar A antes del contraste.

| ID | Decisión propuesta | Prueba de aceptación |
|---|---|---|
| T01 | Conservar [global.json de raíz](../../global.json) en 10, [Dockerfile](../../Dockerfile), API/admin, Worker, Shared, EF, Npgsql, herramientas, esquema y contratos en su configuración actual. | Desde la raíz, SDK 10 efectivo, compilación Release de API y Worker, pruebas API con PostgreSQL y Shared en 10, modelo sin migración nueva y diff del servidor vacío. |
| T02 | Instalar en paralelo SDK 11 estable y workloads compatibles. Fijarlos en un `global.json` bajo `src/TravelCompanion.Mobile`. El inventario local actual solo mostró SDK 10.0.401. | Registrar `dotnet --version` y `dotnet workload list` en raíz y carpeta móvil. SDK efectivo 10 y 11 respectivamente. Restaurar la referencia a Shared `net10.0` desde el cliente y probar intercambio de DTO con la API 10. |
| T03 | Probar el cambio de [mínimo de Android](https://learn.microsoft.com/en-us/dotnet/maui/whats-new/dotnet-11?view=net-maui-11.0) de API 23 a 24. Recomiendo aceptar Android 7.0 como piso en esta etapa sin instalaciones públicas. | Registrar decisión, revisar manifiesto final y ejecutar un arranque en API 24 además del Samsung. Si se exige API 23, detener la migración. Verificar los [mínimos restantes](https://learn.microsoft.com/en-us/dotnet/maui/supported-platforms?view=net-maui-11.0) sin elevarlos por rutina. |
| T04 | Elegir versiones estables compatibles de MAUI, Android SDK, JDK, workload Apple y Xcode. La CI actual fija iOS 10.0.401 y Xcode 26.6. | Contrastar [versiones Apple](https://github.com/dotnet/macios/releases) con la [imagen macOS](https://github.com/actions/runner-images/blob/main/images/macos/macos-26-arm64-Readme.md). Verificar `xcodebuild -version`. Si falta el par requerido, avanzar Android y bloquear integración hasta disponer de un runner compatible. |

### M11-02 · P0 · Migrar el proyecto móvil y su cadena de compilación

Hacer cambios pequeños en la misma rama. Actualizar proyecto y CI de forma coordinada. Mantener separados los ajustes de compatibilidad que requieran reproducir un defecto.

| ID | Cambio mínimo | Prueba de aceptación |
|---|---|---|
| C01 | En el [proyecto móvil](../../src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj) migrar los cuatro destinos a `net11.0-android`, `net11.0-ios`, `net11.0-maccatalyst` y `net11.0-windows10.0.19041.0`. Alinear Controls y Controls.Maps, hoy 10.0.60, al mismo parche estable 11. | Restauración limpia. Revisar Logging.Debug, MVVM, Oscore, BillingClient y dependencias nativas. Cambiar solo lo necesario. Compilar Release, revisar enlazado, trimming y advertencias nuevas. |
| C02 | Sustituir comparaciones literales de TFM en firma, versión iOS, URL Release, `ValidateBetaProfile` y StoreKit por condiciones de plataforma equivalentes. Conservar [localización XAML](../../Directory.Build.props). | Probar Release normal, revisión local y beta. Deben fallar combinación de perfiles, beta Debug, beta fuera de Android, HTTP y origen ausente. Verificar además rechazo del servicio original y de sobreescrituras en [BetaApiOrigin](../../src/TravelCompanion.Shared/BetaApiOrigin.cs) y [el resolvedor móvil](../../src/TravelCompanion.Mobile/Services/ApiEndpointResolver.cs). |
| C03 | Revisar [MapUpdateBatching](../../src/TravelCompanion.Mobile/Platforms/Android/MapUpdateBatching.cs), específico de Maps 10, el target privado de `IncludeAppleMapPins` y el enlace de StoreKitBridge. | Verificar actualizaciones de pines sin duplicados al cambiar de ciudad, símbolo y recurso Apple incluidos, simulador iOS arm64 sin firma y compilaciones de Mac Catalyst y Windows en hosts adecuados. Registrar cobertura física Apple aparte. |
| C04 | Adaptar [CI](../../.github/workflows/ci.yml) y [publicación local y por SSH](../../scripts/Publish-Mobile.ps1) a SDK 11 solo en pasos móviles, directorios, rutas de salida y TFM. | Android estándar y beta Release, iOS y pruebas móviles en verde. Conservar Build, PostgreSQL y ReleaseCandidate de backend en 10, incluidas dependencias previas a generar `validated-release`. Validar por PR a una rama cubierta o ejecución manual en el SHA correcto. |
| C05 | Mantener la ejecución actual de Mobile.Tests en 10. Agregar una ejecución en 11 con destino condicional solo para las fuentes móviles enlazadas. Conservar SyncHarness y LogoutHarness en 10. Api.Tests también referencia SyncHarness. | Ambas ejecuciones verdes, sin perder casos, y la ejecución en 11 exigida antes de ReleaseCandidate. Verificar perfiles, mapas, caché, sesión y reintentos. XAML e integraciones nativas se prueban por separado. |

La [selección de SDK](https://learn.microsoft.com/en-us/dotnet/core/tools/global-json) depende del directorio de trabajo de la CLI. Ejecutar `dotnet` desde la carpeta móvil, también en el Mac remoto. Pasar una ruta de proyecto desde la raíz no alcanza. La [solución mixta](../../TravelCompanion.sln) incluye Mobile. Probar apertura, restauración y depuración en el IDE. Si la raíz con SDK 10 impide cargar el cliente, ofrecer una entrada móvil bajo SDK 11 y una solución o filtro de servidor que funcione en 10. Documentar y probar ambas rutas antes de integrar.

[MAUI 11 cambia a CoreCLR](https://learn.microsoft.com/en-us/dotnet/maui/whats-new/dotnet-11?view=net-maui-11.0) y modifica controles Android con Material 3. Comparar los perfiles Release que realmente se entregarían. Registrar runtime, compilación anticipada y recorte efectivos. Revisar opciones exclusivas de Mono en scripts y propiedades importadas. Dejar NativeAOT, rediseños, optimizaciones y cambios de API fuera del experimento.

## 3. Comparación en el Samsung SM-S948B

### M11-03 · P0 · Preparar dos pares de APK

| ID | Par A10 / B11 | Qué se puede concluir |
|---|---|---|
| P01 | **Experiencia real**. Dos APK Release firmados de `com.yuku.travelcompanion.beta`, mismo certificado autorizado en Google Maps y mismas arquitecturas del APK A (arm64-v8a y x86_64 en el candidato actual). Fijar `TravelCompanionBeta=true` y el mismo origen HTTPS aislado. | Uso en el teléfono contra Render sin túnel, depurador ni instrumentación de revisión. La compilación de CI con `beta.invalid` solo comprueba el perfil. |
| P02 | **Laboratorio**. Dos APK Release `com.yuku.travelcompanion.review`, ARM64, `TravelCompanionInternalTesting=true` y `TravelCompanionDiagnosticsEnabled=true`. API 10 local fija en loopback por USB con PostgreSQL descartable. | Repetición controlada, diagnóstico y simulación de fallos. Cumplir [ReviewPerformancePolicy](../../src/TravelCompanion.Mobile/Services/ReviewPerformancePolicy.cs). Jamás habilitar estas pruebas sobre la beta remota. |
| P03 | Registrar SHA-256 de cada APK, manifiesto de fuentes, commit, versionCode, firma verificada, aplicación instalada, ABI, tamaño, versiones de SDK, paquetes y workloads. | Una fila por APK. Comprobar que la instalación corresponde al fichero preservado. Verificar que ambas variantes internas excluyen avisos reales y receptores de alarmas. |

**Instalación secuencial.** A y B usan el mismo identificador dentro de cada par. Así se conserva la autorización de Maps. Comparar por turnos en el mismo teléfono. Evitar clonar la app o crear un paquete alternativo. Antes de reemplazar o limpiar un paquete, verificar que es la instalación de prueba autorizada, que solo contiene datos sintéticos recuperables y que no quedan escrituras pendientes. Si hay dudas, detener el reemplazo. Preservar `.app` y cualquier otra instalación ajena al ensayo.

1. El titular desbloquea Android manualmente. Registrar modelo, versión de Android, parche, idioma, escala, densidad, orientación, modo oscuro, batería, alimentación, temperatura y red. Mantener el sistema intacto. Usar PIN sintético, sin biometría ni TalkBack. Dejar explícita la falta de cobertura de lector de pantalla.
2. Fijar catálogo, zona horaria, fechas, permisos, caché inicial y estado de acceso. Para escrituras usar viajes sintéticos equivalentes e independientes por versión y repetición. Verificar recuentos y revisiones iniciales. Separar el primer uso tras instalación limpia, el inicio con proceso detenido y datos conservados, y el uso en caliente.
3. Ejecutar primero un ensayo funcional limpio por versión, sin restauración automática de datos. Probar aparte **A → B sobre la instalación de prueba** con misma firma y código de versión superior, para detectar pérdida de sesión, agenda descargada o caché cifrada. Si requiere volver a entrar, comprobar recuperación por PIN. No mezclar esta actualización con las mediciones limpias.
4. Para recorridos cronometrados usar cuatro bloques **A(3), B(3), B(2), A(2)**. Reiniciar las mismas condiciones en cada bloque. Alternar V7 y V21. Obtener cinco observaciones válidas por versión, viaje y escenario. Si hay que volver de B a A, reinstalar limpiamente solo el paquete de prueba autorizado. Evitar forzar un descenso de versión. Dejar enfriar el teléfono y estabilizar el servidor antes de cada bloque. Etiquetar aparte cada arranque en frío de Render y conservar fallos e interrupciones con su motivo.
5. Conservar evidencia anonimizada por serie. Evitar capturas de PIN, datos personales, números de serie, tokens, claves, ubicaciones privadas o cuerpos HTTP. Cerrar solo procesos y túneles temporales propios. Verificar al terminar que el teléfono mantiene sus ajustes iniciales.

### M11-04 · P0 · Repetir el mismo guion funcional en A y B

Evaluar los recorridos reales en `.beta`. Reproducir cortes e inyección de fallos de forma controlada en `.review`. Informar el entorno en cada resultado. Si falta probar una condición en remoto, conservarla pendiente en ese entorno.

| ID | Recorrido | Resultado observable |
|---|---|---|
| S01 | **Free sin cuenta**. Crear viaje con ubicación denegada. En Tokio y Kioto tocar directamente marcadores gratuitos y restringidos. | Mapa real, azul con tilde y rojo con candado. El seleccionado pasa a dorado, conserva símbolo y queda visible. La ficha coincide y oculta información privada. Probar ES/EN y 100/150 % solo con controles de la app. Si faltan, anotar combinaciones bloqueadas. |
| S02 | Probar superposición, flechas, cierre, cambio de ciudad, Osaka sin gratuitos, ciudad vacía, reintento y regreso. Cambiar PIN cinco veces, incluyendo doble toque, Atrás y una salida sin red. | Prioridad gratuita, selección restaurada, demo de 30 minutos y salida por PIN. Sin pedido repetitivo de ubicación ni regreso a una sesión privada. Usar datos de laboratorio para los casos ausentes en Render. |
| S03 | **V7**. Desde Free entrar con PIN de acceso completo. Configurar fechas y hotel de Tokio, visita y cena D3. Generar, descartar y aceptar una propuesta de catálogo. | Siete fechas, dirección conservada tras renombrar hotel, una sola actividad elegida, agenda correcta al reabrir. |
| S04 | **V14**. Tokio, Kioto y Osaka. Modificar trenes D5 y D10, aplicar segunda semana y abrir D7/D8. | Hotel de llegada y recomendaciones de la ciudad correcta. Semana 1 intacta. Probar catálogo vacío y con oferta. Mantener Places de pago desactivado. |
| S05 | **V21**. Tres semanas, traslados D8 y D15, regreso a Tokio en D18 y reserva D20. Interrumpir y reanudar descarga. | Se conserva cada base, incluida la primera. Verificar D7/8, D14/15, D18 y D21 sin API, también días sin abrir. Reconciliar una edición una única vez al reconectar. No exigir cartografía offline. |
| S06 | Cambiar titular y viaje, cerrar sesión, volver desde segundo plano, recibir respuesta tardía y probar sesión vencida, revocada y solo lectura. | Aislamiento de agenda, mapas y caché. Acceso denegado conocido prevalece sobre datos locales. Sin escritura ni aplicación de propuestas indebidas. |
| S07 | INT-01/02. En laboratorio perder el acuse después de confirmar, reiniciar y reintentar con la misma clave. Probar doble toque, cancelación previa y tren editado desde otra sesión. | Una fila, una revisión efectiva y un consumo. Rechazar clave reutilizada con datos distintos. Cancelación previa sin alta. Conflicto visible, recarga sin sobrescritura. Corroborar por API y persistencia. |
| S08 | Revisar mapas, calendario, campos, botones, teclado, listas e imágenes en Release. Probar carga, vacío, error, reintento, textos largos y reanudación. | Misma ruta y tareas en A/B. Capturas equivalentes, sin cortes ni superposición, estilo editorial preservado, etiquetas localizadas y controles de al menos 48 dp. |

### M11-05 · P1 · Medir antes de decidir

**MED-01/02, recorrido completo.** Usar el protocolo de cinco muestras de M11-03 para V7 y V21 en laboratorio y repetir en HTTPS lo que permita la cuota de la beta, registrando faltantes. V14 sirve para comprobar transiciones funcionales. Medir con las mismas marcas de inicio y fin y el mismo método en A y B. Separar tiempos de red y automatización cuando sea posible. Informar cada muestra, mediana y máximo por escenario y entorno. Si solo se dispone del cronómetro manual, indicarlo y evitar conclusiones sobre diferencias pequeñas.

| ID | Desde | Hasta o medida |
|---|---|---|
| D01 | Abrir con el proceso detenido y sesión equivalente | Agenda visible que admite interacción. Si se requiere PIN, medir también desde confirmar el PIN. |
| D02 | Pulsar Crear viaje y después tocar el mismo pin | Dos intervalos independientes hasta mapa utilizable y hasta ficha correcta. Identificar caché de mapas fría o caliente. |
| D03 | Pulsar D2 y volver a D1 en caliente | Día correcto interactivo. Registrar tirones en desplazamiento y memoria PSS antes y después de diez cambios. Repetir ciclos y comprobar si se liberan páginas. |
| D04 | Pedir planificación D1–7 | Propuesta utilizable. Descartarla y constatar que la agenda sigue igual. |
| D05 | Iniciar la descarga completa | Estado «Listo sin conexión». Medir aparte la reapertura hasta poder consultar la agenda sin API. |

Aplicar D02 también en Free sin viaje. En HTTPS medir lo observable desde el cliente sin interceptar TLS. Para el corte, usar aislamiento autorizado por aplicación. Si no está disponible, marcar la prueba HTTPS bloqueada y repetir en laboratorio cortando la API local, incluidas conexiones abiertas. Conservar el resto de la conectividad del Samsung. Registrar solicitudes, bytes conocidos y respuestas de tamaño desconocido donde haya contadores fiables. Usar «sin dato» ante falta de medición. Revisar tiempos de cuadros en una pasada aparte con la misma traza y frecuencia observada. Un aumento puntual de PSS requiere diagnóstico antes de concluir que hay una fuga.

**R14, laboratorio local.** Reutilizar [el protocolo nativo](../roadmap-r14-performance.md) con la misma base sintética para ambos, 128 recomendaciones y 250 recuerdos si se reproduce la muestra original. Identificar cualquier variante. Cinco calentamientos y treinta muestras **por operación y versión**, primero A y luego B. Reservar cuota para 35 propuestas por lote. El valor base de 30 se queda corto. Solo en el proceso local descartable usar, por ejemplo, `StorePurchases__DailyAssistantLimit=100` con compras apagadas y restaurar el estado inicial por lote. Mantener intactas las cuotas de Render.

| ID | Herramienta existente | Evidencia aceptable |
|---|---|---|
| D06 | [Arranque Android](../../scripts/measure-android-startup.ps1) | p50 y p95 de espera y primer dibujo informado. Separar del tiempo hasta agenda utilizable. Conservar dibujo ausente como dato faltante. |
| D07 | [Operaciones Android](../../scripts/measure-android-operations.ps1) en `//main/`, con sesión y viaje | Lotes completos de `bootstrap`, `trip`, `journal` y `planning` de un día sin aplicar. Mismos permisos, datos y caché. Una salida por operación, APK y manifiesto de fuentes. |
| D08 | [Comparador nativo](../tools/compare-native-performance.ps1) | Contrastar resúmenes compatibles de D07. p50 y p95 de duración y asignaciones, solicitudes, lecturas y bytes. Invalidar lotes incompletos o fallidos. Separar totales, medidas de pantalla y tiempos internos. |

No comparar con cifras históricas del emulador ni mezclar el par local con el par HTTPS. La prueba mide el cambio completo de MAUI, runtime, dependencias y compilación. Para atribuir una diferencia a una causa individual se necesita aislarla en otro ensayo.

## 4. M11-06 · P0 · Decidir y poder volver a A

Calcular el cambio porcentual como `100 × (B − A) / A` para valores positivos de A. En duraciones, memoria y tráfico, un aumento indica mayor coste. Si A vale cero, registrar el cambio absoluto e investigar cualquier trabajo adicional. Los umbrales sirven para repetir y diagnosticar. No prometen mejoras ni fijan tiempos absolutos en CI.

| ID | Señal | Decisión |
|---|---|---|
| G01 | Mediana de D01–D05 más de 20 % peor, o variación de más del 10 % en R14 | Repetir el bloque completo invirtiendo el orden, con la misma preparación. Conservar ambas series. Aislar red, temperatura, datos y versión. Si persiste un deterioro, documentar causa e impacto y exigir corrección o aceptación explícita antes de integrar. |
| G02 | Cierre, ANR, bucle de red, retención sostenida confirmada, fuga entre titulares, mapa inutilizable, pérdida o duplicación de datos, o tarea crítica afectada | Frenar B. Reproducir también en A. Si falla A, resolver sobre 10 y renovar la referencia. Si falla solo B, corregir en la rama y repetir los controles afectados. |
| G03 | Resultado incompleto, artefactos no comparables, plataforma sin compilar o CI obligatoria pendiente | Mantener la beta 10. Documentar bloqueo, responsable y condición de reanudación. Una prueba unitaria verde no certifica el teléfono. |
| G04 | B cumple los recorridos, incluidas actualización y vuelta atrás, sin bloqueantes ni regresiones sin resolver | Revisar diff y pruebas del SHA final, repetir la sesión independiente de V7 sobre B y proponer integración del cliente. Mantener el backend en 10. Revisar antes cualquier despliegue automático asociado a `main`. La publicación y el despliegue quedan fuera de este plan. |

**Ensayo de vuelta atrás.** Preservar el APK A firmado y un viaje de control sincronizado. Tras probar B, comprobar desde una segunda sesión que el servidor contiene la última edición una sola vez. Si quedan cambios sin sincronizar, conservar B y recuperar esos cambios antes de limpiar nada. Con autorización, reinstalar A limpia, entrar con PIN, volver a descargar y cotejar fechas, hoteles, reservas y revisión. Ante fallo, detener la distribución de B. No hay migración inversa de datos ni cambio de API previstos.

**Entrega para decidir.** Publicar internamente un resumen sin secretos con los bloqueos, responsables, enlaces a CI y referencias a artefactos locales. Guardar las muestras individuales fuera de Git. Completar una fila por criterio, perfil, escenario y métrica, conservando incidentes, comandos y resultados por separado.

| ID · entorno · viaje · medida | A · SHA y resultado | B · SHA y resultado | Diferencia y repetición | Evidencia y decisión |
|---|---|---|---|---|
| D01 · HTTPS · V7 · ms hasta agenda | Pendiente | Pendiente | Sin medir | Pendiente |

**Primer paso del próximo goal.** Comprobar A01 y A02 sobre el APK ya instalado con el Samsung desbloqueado. Continuar con A03–A05. Solo después iniciar M11-01. Si el primer control queda bloqueado, registrar qué falta y avanzar las comprobaciones independientes de la beta 10.
