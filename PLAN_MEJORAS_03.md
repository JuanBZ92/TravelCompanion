# Viaje pago en Japón · Plan de aceptación

Base del 17 de diciembre de 2026 · `a78ef115b7c215907250531ac31bdc820f030d69`. Se conservan las pruebas y los archivos previos del árbol de trabajo. Escenarios originales en [pruebas-viaje-pago](docs/plans/pruebas-viaje-pago.md). El estado inicial es pendiente en todas las filas. El [registro](IMPLEMENTACION_03.md) y la [matriz de cierre](VERIFICACION_03.md) distinguen implementación, pruebas automáticas y revisión nativa para cada ID.

| Lote y prioridad | ID | Flujo de producción y aceptación | Verificación |
|---|---|---|---|
| 1 P0 | L-80.a | AppShell y FreeMap. Cambiar PIN tras cancelar bases deja login en el mismo proceso, incluso con doble toque. | Cinco ciclos consecutivos, Atrás, evento tardío y recuperación sin red. |
| 1 P0 | PAGO-10 | Sesión y permisos por viaje. Otro titular, Free, solo lectura y permisos vencidos o revocados no heredan datos o edición. | Cambio A/B, selección ajena, expiración y caché. |
| 1 P0 | PAGO-11 | Desde Free se puede ingresar por PIN. El canje del mismo borrador conserva su identidad. | Cambio nativo, canje simulado y reintento. |
| 2 P0 | PAGO-05.a | Editor de actividad. Crear con zona del viaje, editar conservando la zona explícita y rechazar horas o zonas inválidas. | Tren Tokio 09:00–11:15, 135 minutos, recargar y editar desde otro huso. |
| 2 P0 | PAGO-05.b | Recordatorios. Mostrar zona y vista previa en ES/EN. | Avisos simulados a 180 y 45 minutos, desactivados sin alertas. |
| 3 P0 | PAGO-06 | Mapa y agenda. La coincidencia YUKU conserva identidad y evita Google. | Caché y catálogo del servidor, agregar y volver a entrar. |
| 3 P0 | PAGO-07 | Búsqueda manual. Solo sin coincidencias y con permiso puede intervenir Google Places. | Doble con contadores, denegación, origen y guardado. |
| 3 P0 | PAGO-12.a | Autocompletado de lugares y hoteles. Una coincidencia entre todas las ciudades basta, sin mensaje vacío. | Tokio con resultado y Kioto sin él, caché fría y caliente, cero solicitudes externas. |
| 3 P0 | PAGO-12.b | Sugerencias y selección. Conservar ciudad y origen, descartar respuestas viejas, permitir entrada manual. | Cambio de consulta y viaje, vacío, fallo y deduplicación. |
| 4 P1 | PAGO-15.a | Generación y reemplazo de siete días exclusivamente con catálogo autorizado del viaje activo. | Catálogo abundante, escaso y vacío, permisos mixtos y cero Google. |
| 4 P1 | PAGO-15.b | Propuesta. Mostrar huecos, respetar fechas, ciudades, preferencias, ritmo, hoteles y reservas fijas. | Android, tren de traslado y control de duplicados. |
| 4 P1 | PAGO-15.c | Descartar sin cambios, guardar solo la selección, revalidar autorización y revisión. | Reemplazar, descartar, aceptar y repetir tras pérdida de respuesta en PostgreSQL. |
| 5 P1 | PAGO-02 | PIN ya asignado y activo. Habilitar configuración y edición sin contador Free. | Login HTTP y Android limpio. |
| 5 P1 | PAGO-03 | Configuración. Fechas, alta, cambio y eliminación de ciudades y hoteles. Base de llegada compartida. | Siete días en dos ciudades, visitas, restaurante y transporte. |
| 5 P1 | PAGO-04 | Configuración. Rechazar fechas inválidas, huecos, solapamientos y recorte destructivo. | Límites de 1 y 91 días, comprobar datos tras el rechazo. |
| 5 P1 | PAGO-08 | Agenda. Doble toque, cancelación, pérdida del acuse y edición concurrente sin duplicar ni sobrescribir. | Clave estable, conflicto y sesión expirada. |
| 5 P1 | PAGO-09 | Recarga completa del viaje, incluso desde otra instalación. | Comparar lectura independiente, hoteles y reservas. |
| 6 P1 | PAGO-13.a | Descarga y lectura sin red. Diferenciar preparación completa e interrumpida. | Descargar y desconectar API, comprobar agenda y bases. |
| 6 P1 | PAGO-13.b | Escritura y reconexión. Sin confirmación ficticia ni datos entre titulares. | Cortar servicio, reintentar y verificar un solo resultado. |
| 7 P1 | L-80.b | Mapa Free. Botón completo, pines y ficha seleccionada visibles. | ES y EN, escalas 100 % y 150 %, ubicación denegada. |
| 7 P1 | PAGO-14 | Pantallas de acceso, bases, agenda y planificador. Teclado, botones de 48 dp, scroll, estados de espera, error y reintento. | Android Release, ES y EN, texto normal y ampliado. |
| 8 P0 | PAGO-01 | Compras simuladas. El comprobante corresponde al titular y se procesa una vez. | Verificador falso y repetición, sin ventas ni emisión real de PIN. |
| 8 P0 | CIERRE | Candidato interno del mismo código. | API, Worker, Shared, Mobile, PostgreSQL, APK, QA y huellas. |

Usar un titular sintético, Tokio y Kioto del 10 al 16 de mayo de 2027, con el día 13 compartido, Sakura QA y Kamo QA. Usar PIN, API local y bases descartables. No tocar el teléfono personal, activar TalkBack, conectar proveedores comerciales, publicar ni hacer commits. No implementar un nuevo sistema de sincronización, zonas elegibles, pagos reales o emisión automática de cuentas. Cualquier validación impedida por el entorno queda identificada sin certificarla.
