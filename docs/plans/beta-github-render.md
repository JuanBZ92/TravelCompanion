# Beta interna con GitHub Actions y Render

19 de diciembre de 2026. Seguimiento de [la beta HTTPS](beta-https-render.md) y [VERIFICACION_04](../../VERIFICACION_04.md).
La decisión de usar GitHub Actions reemplaza Azure Pipelines y la validación de Terraform como condición de publicación. Se conservan las comprobaciones de aplicación, datos y versión.

| ID | Flujo y criterio | Verificación | Estado inicial |
|---|---|---|---|
| GH-01 | GitHub recibe el candidato y comprueba el SHA publicado con permisos mínimos | Verificar eventos de rama y PR, permisos, dependencias fijadas y ausencia de credenciales de despliegue | Pendiente |
| GH-02 | Compilar API y Worker y ejecutar pruebas de API, Mobile y Shared | Revisar ejecución, TRX y omisiones | Pendiente |
| GH-03 | Validar PostgreSQL real, migraciones y concurrencia | Servicio temporal y pruebas relacionales incluidas, herramientas de respaldo compatibles | Pendiente |
| GH-04 | Compilar Android Release, perfil beta y simulador iOS | Revisar resultados separados y excluir el APK de ensayo de la distribución | Pendiente |
| GH-05 · REL-03 | Publicar validated-release solo tras controles satisfactorios | Cotejar SHA, rama, ejecución, DLL y migraciones SQL en el artefacto con el commit remoto | Pendiente |
| GH-06 | Desacoplar Azure y Terraform de la ruta de publicación | Revisar dependencias de CI, documentación y que no se modifiquen recursos heredados | Pendiente |
| GH-07 · REL-01/04 | Desplegar el candidato verificado en Travel Companion Beta sin modificar el entorno existente | Destinos y coste, respaldo, migración, aislamiento, salud, SHA real y procedimiento de retorno | Pendiente |
| GH-08 · MAP-01/02 | Verificar el mapa Free en el teléfono del titular | Repetir [la matriz de mapa](free-map-pins.md) y separar prueba física, laboratorio y beta remota | Pendiente |
| GH-09 | Corregir NU1902 y NU1903 del backend detectadas en la nueva CI | Revisar las versiones resueltas de Xml y Pkcs para API, Worker y pruebas, auditar las dependencias y repetir las suites | Detectado en CI |

## Preparación y control de cada candidato

- GH-01 a GH-05. El [workflow](../../.github/workflows/ci.yml) se ejecuta en pushes y PR de las ramas indicadas y admite ejecución manual. No emplea secretos de despliegue. Los PR prueban el merge sin empaquetarlo. Una ejecución de rama debe cerrar los cinco trabajos en verde. Para cada revisión, consultar la [lista de ejecuciones](https://github.com/JuanBZ92/TravelCompanion/actions/workflows/ci.yml?query=branch%3Acodex%2Fbeta-https), revisar los TRX y descargar el artefacto del mismo intento. Cotejar SHA, rama, ID, intento y digest antes de usarlo. Los artefactos se conservan siete días. Si caducan, repetir la ejecución.
- GH-02 y GH-04. La [primera ejecución](https://github.com/JuanBZ92/TravelCompanion/actions/runs/50476218972) detectó el uso del SDK 11 preinstalado, la incompatibilidad del workload iOS con Xcode y la restauración de Shared para el destino incorrecto. Se fija la familia .NET 10 en `global.json`, se restaura Shared por separado y se usa la combinación Xcode 26.6 y workload 10.0.401 en el simulador arm64. El [segundo intento](https://github.com/JuanBZ92/TravelCompanion/actions/runs/50476578365) confirmó que el SDK iOS 26.5.10318 exige Xcode 26.6. La prueba móvil de reemplazo de visita verifica explícitamente español, inglés y el caso de cultura invariable sin cabecera de idioma. Pasaron los 11 casos de DayPlanClientTests en Windows.
- GH-03. Las pruebas de API usan PostgreSQL 16 en loopback. El respaldo usa las herramientas del propio contenedor. Además de comprobar el resultado del proyecto, el trabajo busca en el TRX los casos de migración, alta repetida y recuperación con rotación de certificado. Se probó ese control localmente con un TRX de API y otro sin las pruebas requeridas. La validación local de YAML, permisos, dependencias de trabajos y sintaxis Bash pasó. Los ejecutables opcionales actionlint y act no estaban instalados. La ejecución real en GitHub determina el resultado.
- GH-06. Azure Pipelines y Terraform salieron de la ruta de publicación. Se conservan las definiciones históricas en `infra/terraform`. No aplicar ni destruir recursos de Azure. El procedimiento actual está en [Render](../render-deploy.md#internal-https-beta).
- GH-07. El espacio **Travel Companion Beta** ya contenía el servicio Docker gratuito **TravelCompanion Beta**, Frankfurt, con URL `https://travelcompanion-beta.onrender.com`. Su primer intento desde `main` terminó en `update_failed` para `b63a09f`, sin una versión sana previa. No había base ni variables de servicio. Se desactivó el despliegue automático solo para la beta. El [Blueprint](../../render.beta.yaml) refleja el servicio existente. No crear un duplicado. En el primer despliegue, en caso de fallo detener la distribución y suspender solo el candidato si hubiera quedado activo. Mantener el respaldo y la lista externa de PostgreSQL cerrada.
- GH-08. ADB aún no detectaba un Android al preparar el cambio. La comprobación de Maps depende de cartografía real, permisos y firma del paquete final. El APK de CI usa un dominio reservado y no se distribuye.
- GH-09. El primer build avisó de vulnerabilidades en [System.Security.Cryptography.Xml](https://github.com/advisories/GHSA-7hqp-7c5m-4vq6) y [Pkcs](https://github.com/advisories/GHSA-846f-f764-76mx) 10.0.10. La referencia de Xml se actualizó a 10.0.16 y el grafo de la API resolvió Pkcs en la misma versión. Comprobar los avisos de NuGet en el nuevo SHA. No se suprimieron los avisos de vulnerabilidad.

## M11-00 · Corrección de la agenda en la beta MAUI 10

Criterios registrados antes de modificar el cliente. Evidencia por versión en [validación del Samsung](maui-net11-validacion.md). Sin cambios de API.

| ID | Flujo y criterio | Verificación | Implementación | Automática | Samsung |
|---|---|---|---|---|---|
| R1-01 | Aplicar ideas desde D8 actualiza D10 ya visitado sin esperar el vencimiento de la caché. | Prueba del flujo de confirmación y repetición en V14 antes de dos minutos. | Hecha | Pasa, publicación comprobada | Pasa en 156. D10 actualizado 57 s después de la visita inicial y 8 s tras la captura de guardado |
| R1-02 | Mantener las demás actividades y evitar duplicados, incluso tras un acuse repetido o desactualizado. | Verificar ID y revisión con pruebas de reintento, servidor y agenda. | Hecha | Pasa, acuse repetido y anterior | Pasa en 156. Una sola alta y los 58 ID conservados al reingresar. Reenvíos simulados en laboratorio |
| R1-03 | Un error de red, cancelación o cambio de titular no publica la propuesta como aplicada en otra sesión. | Pruebas de sesión y fallo, reabrir la agenda sin red. | Hecha | Pasa, incluida salida antes de la respuesta | Reanudación sin red en V14, V21 y V7 y cambios de titular en 156. Respuesta tardía en laboratorio |
| R1-04 | Conservar el acceso y la navegación del perfil de beta. | Compilación Android Release, origen, firma y APK exacto, validación de mapa y viajes afectados. | Hecha | Release y firma de 156 verificadas | APK instalado y cotejado. Mapa ES/EN al 100 %, cinco salidas y relectura de los tres viajes en 156. A02 al 150 % pendiente |

## M11-00 · R2 · Tamaño de los botones del mapa en Android

Criterios fijados antes del cambio. La beta 156 confirmó un ancho efectivo inferior a 48 dp en los dos botones de zoom de la ficha. Repetir con el nuevo APK sin modificar la API ni los ajustes del sistema.

| ID | Flujo y criterio | Verificación | Implementación | Automática | Samsung |
|---|---|---|---|---|---|
| R2-01 | Los dos botones de zoom se pueden pulsar en 48 × 48 dp o más en los mapas de Android. | Árbol nativo y toques cerca de los bordes de cada control con comparación del mapa. | Hecha | Árbol y comparación de píxeles | Pasa en 159. Dos controles de 180 × 180 px, cuatro toques efectivos por mapa en cuatro pantallas |
| R2-02 | Las acciones se distinguen en español e inglés, sin duplicados ni botones de zoom sobre una ficha sin mapa. | Recursos, estados con y sin dirección, cierre y reapertura. | Hecha | Recursos ES y EN | Pasa en 159. Free y ficha en ambos idiomas, sin zoom al faltar dirección en D3 |
| R2-03 | Se conserva el acceso Free y por PIN, el punto seleccionado, la cartografía y la navegación. | Android Release, origen, firma, marcadores de Tokio y Kioto, fichas y agenda. | Hecha | Release y firma de 159 verificadas | Pasa en 159. Pines en ambas ciudades, mapa con PIN y dos tipos de ficha |
| R2-04 | El resumen inicial de Free deja visibles y operables ambos botones de zoom, también al cerrar una ficha y cambiar de ciudad. | Comparar límites del panel y botones, tocar ambos bordes y revisar capturas. | Hecha | Árbol y recortes comparados | Falla en 157. Pasa en 158 y 159 tras cerrar y cambiar de ciudad |
| R2-05 | Sin ciudad cargada, Free evita la cartografía predeterminada ajena al viaje y los botones detrás de Reintentar. Al recuperar datos aparecen mapa y zoom. | Provocar error sin vista previa, comprobar ausencia de botones y reintentar en la misma instalación. | Hecha | Árbol sin zoom al faltar datos y dos controles al volver | Falla en 158. Pasa en 159 al desconectar la beta y recuperar Osaka con Reintentar |
| R2-06 | Al tocar un marcador de la ficha, la barra automática de Google no queda detrás del zoom. Se mantiene la acción propia para abrir Maps y sus restricciones. | Comparar el árbol tras tocar el marcador y verificar el botón de la app, sin salir a Google Maps. | Hecha | Árbol tras el toque y Release 160 | Falla en 159. Pasa en 160. Sin barra nativa superpuesta, botón de la app disponible según acceso en las cuatro pantallas |

## M11-00 · R3 · Búsqueda del viaje en Android

| ID | Criterio observable | Prueba | Estado |
|---|---|---|---|
| R3-01 | Campo y botón de borrado de la búsqueda de viaje con área mínima de 48 dp. | Medir el árbol en Android Release y tocar los extremos del botón. | 160 falló con 165 × 176 px y 161 con 180 × 176. En 162 pasa con 180 × 180 px y toques en esquinas opuestas. |
| R3-02 | Edición, teclado, borrado, estado vacío, filtros, apertura y vuelta a la agenda en ES y EN. | Buscar con 130 caracteres, borrar, buscar Gion y abrir la coincidencia. | Pasa en español con 162, capturas 560–566. Falta repetir en inglés. |

## M11-00 · Estado de salida de la beta MAUI 10

Registro del 19 de diciembre de 2026. Se conservan las comprobaciones por versión en el [informe del Samsung](maui-net11-validacion.md) y el alcance en el [plan](maui-net11.md). Cada fila distingue el resultado de la comprobación de la capacidad de la aplicación. La CI del SHA base no certifica el APK local 160.

| ID | Implementación o condición | Automática | Nativa | Evidencia | Bloqueo |
|---|---|---|---|---|---|
| A01 | Escritura y recuperación HTTPS | API 200, base OK y lectura independiente | Pasa en 160 | V7, revisiones 8 → 9 → 10, capturas 499–504 | Ninguno para esta edición |
| A02 | Mapa Free, R2-01 a R2-06 | Lógica de pines y recursos | Parcial | S01 y S02 | Escala al 150 % |
| A03 | Altas y recuperación de los tres viajes | HTTP, pruebas de lógica y PostgreSQL | Parcial | Alta en 155, instalaciones independientes en 156 y 159, cambio de titular en 160 | Repetir con viajes remotos en blanco y completar S06 y S08 |
| A04 | V7 por otra persona | No aplica | Diferida por el titular | Ficha A04 disponible | Probador y V7 nuevo |
| A05 | Revisión de salida | Artefacto firmado, restauración de fuentes y datos iniciales | Parcial | Informe, 36 controles y omisión explícita | A02 a A04 pendientes |
| S01 | Acceso anónimo y marcadores | Pasa en lógica | ES/EN 100 % en 159 y 160 | 392–405, 411–424, 478–482, 516–530 | La app carece de ajuste de escala propio |
| S02 | Selección, retorno, error y red | Ciudad vacía en lógica | Cinco salidas y retorno sin red en 156 y 160. Reintento en 159 | 406–408 y 531–541 | Consolidar los gestos en un mismo candidato |
| S03 | Agenda y propuesta de V7 | Pasa en laboratorio | Alta, reingreso y edición | Fichas V7 y A01 | Repetir alta en el candidato definitivo |
| S04 | V14 y cambio de semana, R1 | Con y sin oferta en Osaka | D10 inmediato en 156. Relectura en 160 | R1 y 505–506 | Alta nueva y oferta vacía solo en laboratorio |
| S05 | V21, descarga y edición | Pasa en laboratorio | Interrupción y recuperación offline en 156. Fechas, reserva, descarga y lectura sin red en 160 | 307–328, 507–513 y 542–549 | Consolidar sobre una instalación nueva |
| S06 | Sesión, viaje y restricciones | 12 casos HTTP y lógica de sesión | Cambio de titular y reanudación | S06 y resumen de acceso en r2d | Perfiles, permisos y respuesta tardía en el dispositivo |
| S07 | Acuses, concurrencia y cancelación | 39 casos enfocados del control inicial, regresión móvil en 160 | Doble toque en 155 | S07 e INT-01/02 | Las pérdidas de acuse se simulan en laboratorio |
| S08 | Pantallas Release y mapa | Recursos y lógica, build Release | Zoom en cuatro pantallas. Calendario, teclado y consulta larga. Borrado en español | R2, 478–498, 550–557 y R3 | R3 en inglés, textos largos en fichas, área de pines y escala al 150 % |

Decisión provisional. Mantener M11-00 abierto. No iniciar M11-01.
