# YUKU Free · Una tarde en Kioto

Implementar las ocho vistas de [Una tarde en Kioto](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=21-739) en el cliente MAUI. La referencia aprobada es la lámina 04 con fondo Hoja, acción principal Cedro y secundaria Lino. Consultar el [taller de materiales](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=19-677) para recursos. La lámina 05 conserva las pruebas de color anteriores.

**Resultado esperado.** Quien entra por primera vez entiende que puede empezar gratis sin cuenta, encuentra un lugar que puede abrir y arma su viaje. Quien ya tiene PIN puede retomarlo. La ficha de un lugar restringido permite seguir explorando sin comprar.

## Alcance y punto de partida

- Base observada al planificar, `2d0ac8c4df33531e53d72be65dd4b6c4c177beb6` en `main`, con cambios previos tanto en el índice como fuera de él. El SHA solo identifica la base. Al iniciar, registrar `git status --short`, ambos diffs y las huellas de los archivos afectados, incluidos los nuevos. Conservar todo el trabajo ajeno. No restaurar archivos desde HEAD, limpiar, cambiar de rama ni modificar el índice para separar tareas.
- Hay cambios locales en las páginas de acceso y mapa, recursos ES/EN, ajustes Android, creación de viaje y pruebas. Preservar el control de texto ampliado de la beta, la medición del encabezado, la espera de cámara, la corrección del encuadre y las validaciones del viaje. Revisar de nuevo el diff antes de tocar cada zona.
- Ocho estados de usuario sobre las páginas y servicios actuales. Reutilizar `LoginPage`, `FreeMapPage`, `BuilderSetupPage`, sus ViewModels, `AppShell` y `EditorialUi`. No crear ocho rutas. El acceso inicial es compartido. Tras autenticar, limitar la variante al modo Free. Cuidar especialmente el formulario compartido con pago.
- Mantener la versión actual de MAUI, el proveedor cartográfico, los permisos, el backend, los DTO, la política de edición y el catálogo existentes. Sin compras, mensajes reales, producción, cambios en Figma, commits, push ni despliegue. Usar datos sintéticos y entornos de prueba. No tocar el trabajo de M11-00 ni presentar su evidencia como validación del nuevo diseño.
- Leer `AGENTS.md`, `src/TravelCompanion.Mobile/AGENTS.md` y `docs/plan-completion.md`. Registrar el avance en esta matriz o en un registro contiguo por los mismos IDs. Cada fila empieza pendiente. Separar **I** (implementación), **A** (pruebas automáticas o inspección identificada) y **N** (validación nativa). Usar P pendiente, OK verificado, F fallo, B bloqueo con motivo, NA sólo si no aplica. Nada se certifica con una maqueta.

## Referencia y orden de ejecución

| Vista | Referencia de 412 × 892 | Entrada real | Lote |
| --- | --- | --- | --- |
| 01 | [Bienvenida](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=21-748) | Abrir sin sesión | K1 |
| 02 | [Explorar Kioto](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=21-803) | Mapa Free o regreso tras cancelar el armado | K2 |
| 03 | [Un lugar para guardar](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=21-923) | Tocar un marcador libre | K3 |
| 04 | [Un lugar con pase](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=21-1043) | Activar Con pase y abrir un punto | K3 |
| 05 | [Retomar el viaje](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=22-1114) | Ya tengo un PIN desde inicio o Tengo un PIN desde mapa | K1 |
| 06 | [Elegir otra ciudad](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=22-1198) | Ciudad sólo con pase y acción de cambiar | K4 |
| 07 | [Empezar un viaje](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=22-1271) | Crear mi viaje cuando corresponde o Armar mi itinerario | K5 |
| 08 | [Lectura ampliada](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=22-1334) | La misma vista 02 con letra al 150 % | K6 |

Ejecutar K0 → K1 → K2 → K3 → K4 → K5 → K6 → K7. Revisar tamaño y accesibilidad al cerrar cada lote. Tratar 08 como comportamiento adaptable desde K2. La tabla describe cómo alcanzar cada vista, no una secuencia obligatoria del 01 al 08.

### K0 · Base visual y protección de la versión actual

| ID | Flujo y condición de aceptación | Comprobación | I/A/N |
| --- | --- | --- | --- |
| K0.1 | Registrar la base local y los fallos preexistentes antes del primer cambio. Delimitar las rutas compartidas con pago y los recursos que ya consume el mapa completo. | Comparar los diffs, identificar usos de iconos y ejecutar pruebas móviles iniciales. | P/P/NA |
| K0.2 | Usar recursos locales de Free y controles editoriales existentes. Fondo y paneles Hoja `#FFFAF2`, campo de PIN Papel `#F8F1E5`, tinta `#412E24`, texto secundario Sepia `#705B4B`, divisores `#DECEB7`. Sin cambio global de Mist ni del tema de pago. | Revisar claves en XAML y capturas Free/pago al cambiar de sesión. | P/P/P |
| K0.3 | Principal Cedro `#8C6250` con Marfil `#FFF9EF`. Secundario Lino `#EFE1CF` con Cacao `#684E3D` y borde `#BD9A7F`. Latón `#B28B5F` sólo para detalles. Navegación simple como texto. Definir estados pulsado, espera, inactivo y foco. | Verificar contraste del texto normal de 5,04 y 5,95 a 1 respectivamente para las combinaciones base. Confirmar legibilidad y jerarquía en dispositivo. | P/P/P |
| K0.4 | Títulos de serif, cuerpo Open Sans 16 y apoyo 14. Botones de 50–54 dp, radio 13, margen 24–28, separación de 10–14 entre acciones. Alturas mínimas adaptables, áreas táctiles de 48 dp o más. La app registra Open Sans y usa serif de plataforma. Comparar con Noto Serif de Figma y documentar cualquier sustitución. | Revisar tipografía, acentos, tamaños, ancho estrecho y foco visible en ES/EN. | P/P/P |
| K0.5 | Integrar el [Fuji](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=19-678) y la [rama](https://www.figma.com/design/IJ9IXKITMuQbBQEdwnpscH?node-id=20-681) como recursos locales optimizados. Fundido sobre Hoja. Decoración sin foco ni descargas al abrir. | Revisar recursos empaquetados y escala en inicio, panel y formulario. Comparar el borde del paisaje y el tiempo de apertura frente a la base, sin inventar cifras. | P/P/P |

### K1 · Bienvenida y PIN, vistas 01 y 05

| ID | Flujo y condición de aceptación | Comprobación | I/A/N |
| --- | --- | --- | --- |
| K1.1 | `LoginPage` muestra YUKU, paisaje, “Japón, a tu ritmo.”, explicación, gratuidad, “Crear mi viaje” y “Ya tengo un PIN”. Ocultar el campo inicial. Conservar diagnóstico y control de escala de beta en una vía secundaria accesible. | Abrir sin sesión, después de salir y en beta. Probar restauración de escala y localización. | P/P/P |
| K1.2 | `LoginViewModel` mantiene el ingreso Free sin registrar una cuenta ni solicitar datos de pago. Respetar `GetAuthenticatedLandingRoute` y `RequiresTripSetup`. Un toque repetido realiza un único ingreso y una sola navegación. | Simular demora, fallo, reintento, regreso y sesión existente. El error aparece junto a la acción que falló. | P/P/P |
| K1.3 | La hoja “Volver a tu viaje” ofrece PIN numérico enmascarado de 4 o 6 dígitos, apertura en cedro y recuperación por correo en lino. Cerrar, Atrás y teclado restauran el foco y limpian el PIN. Conservar recuperación y desbloqueo existentes. | Probar 4/6 válidos, longitudes inválidas, PIN incorrecto, cancelación y red caída con dobles de prueba. Sin PIN en logs ni evidencias. | P/P/P |
| K1.4 | “Tengo un PIN” en mapa abre la misma hoja. Hoy `LogoutAsync` termina la sesión. Evitar cerrar Free antes de confirmar el nuevo acceso. Cancelar o fallar mantiene ciudad, filtro y borrador. Una autenticación válida cambia el contexto, limpia los datos anteriores y respeta el enrutamiento de pago. | Verificar cancelación, rechazo, cambio de usuario y respuesta tardía de la sesión previa en `AppShell`, `AuthSessionService` y flujo de salida. | P/P/P |

### K2 · Mapa Free, vista 02

| ID | Flujo y condición de aceptación | Comprobación | I/A/N |
| --- | --- | --- | --- |
| K2.1 | En `FreeMapPage`, cabecera Explorar, ciudades dinámicas con selección subrayada y acceso a PIN. Mantener el destino visible al abrir fichas. Pie con contador por acceso y “Armar mi itinerario” en cedro. Preservar las pestañas autorizadas por sesión y usar “Diario” en español en Free. | Verificar selección, nombres largos, desplazamiento de ciudades y vuelta desde otra pestaña. Probar cambio Free → pago sin estilos filtrados. | P/P/P |
| K2.2 | En `FreeMapViewModel`, sustituir el salto al primer punto por filtros reales Gratis/Con pase. Inicializar Gratis cuando haya libres. Mapa, posición, flechas y selección comparten la misma lista filtrada. Mantener ambos totales del catálogo. | Conjunto mixto, uno, ninguno y un solo tipo. Cambiar filtro con el mismo objeto Preview debe redibujar el mapa. Comprobar selección inválida tras refrescar. | P/P/P |
| K2.3 | Representar libres en cobre con marca y restringidos con candado neutro. Selección dorada conserva el símbolo y queda por encima. Agrupar puntos restringidos próximos con recuento al alejar. Tocar acerca o permite recorrer los coincidentes, sin inventar ubicaciones ni datos. | Revisar `FreeMapPinStyle`, pines Android/Apple y `BatchedMap`. Probar dos coordenadas idénticas, cambio de zoom, actualización, selección y desmontaje de manejadores. Evitar duplicados y alterar el mapa de pago. | P/P/P |
| K2.4 | Mantener mapa nativo, gestos, créditos y zoom. El plano de Kioto de Figma ilustra la composición. Ajustar el encuadre según cabecera medida, zona segura y panel inferior, incluso al cambiar una ficha o volver a la app. | Extender `FreeMapViewModelTests` y casos de `FreeMapViewport`. Comprobar pines extremos, primer render con cámara tardía y texto grande en dispositivo. | P/P/P |
| K2.5 | La última ciudad solicitada prevalece. Un cambio de cuenta, viaje o acceso cancela resultados tardíos y conserva sólo caché autorizada. Distinguir carga, fallo recuperable, copia sin conexión y catálogo vacío. | Con `FreeMapStoreTests` simular Tokio → Kioto → Osaka y respuestas invertidas, expiración, revocación y reanudación. Sin bucles de red ni datos de otra sesión. | P/P/P |

### K3 · Fichas, vistas 03 y 04

| ID | Flujo y condición de aceptación | Comprobación | I/A/N |
| --- | --- | --- | --- |
| K3.1 | Hoja inferior con tirador, cierre accesible, navegación entre puntos y espacio para el mapa. Un lugar libre muestra categoría localizada, duración si existe, estado gratuito, título y descripción del catálogo si aporta valor. Omitir metadatos técnicos y repeticiones. | Casos con texto largo, descripción ausente, categoría repetida y un solo punto. Cerrar y volver conserva filtro, ciudad y cámara. | P/P/P |
| K3.2 | “Agregar al itinerario” en cedro usa la acción vigente y revalida el acceso. “Abrir en Google Maps” en lino usa el destino autorizado. Conservar límites y mensajes reales de la política Free. | Verificar acción única ante doble toque, fallo y reintento sin duplicado, cancelación, permiso vencido y ausencia de aplicación de mapas. | P/P/P |
| K3.3 | “Una parada con pase” no muestra título, datos de catálogo, dirección, acciones privadas ni información en etiquetas accesibles. Acción principal para volver a lugares gratuitos, con número y plural reales. “Ya tengo un pase” en lino conserva `PaywallNavigation` y la opción de contacto cuando procede. | Probar marcador bloqueado incluso con payload inconsistente, cambio de permiso con la ficha abierta y retorno desde pase. Si no hay lugares libres en esa ciudad, ofrecer elegir otra. | P/P/P |

### K4 · Ciudades sin lugares gratuitos, vista 06

| ID | Flujo y condición de aceptación | Comprobación | I/A/N |
| --- | --- | --- | --- |
| K4.1 | Para una ciudad sólo con pase, ofrecer “¿Adónde vamos?” con filas seleccionables, ciudad actual y “Seguir en …” en lino. Si se cierra, permitir volver al selector sin reapertura forzada. Catálogo totalmente vacío y error de red tienen mensajes distintos. | Simular 0/65, 0/0, catálogo de una sola ciudad, caída y recuperación. No proponer alternativas inexistentes. | P/P/P |
| K4.2 | `FreeMapCityDto` carece de totales. `FreeMapPreviewDto` sí incluye ambos. Reutilizar la vista previa vigente y el caché autorizado por ciudad en `FreeMapStore`. Para totales desconocidos mostrar el nombre y permitir elegir. Cargar al seleccionar mediante el flujo existente. | Contar peticiones al abrir y cerrar el selector. Sin descargar todas las ciudades, fijar cifras de la maqueta ni confundir desconocido con cero. | P/P/P |

### K5 · Armado del viaje, vista 07

| ID | Flujo y condición de aceptación | Comprobación | I/A/N |
| --- | --- | --- | --- |
| K5.1 | `BuilderSetupNavigation` abre una sola instancia. En Free, `BuilderSetupPage` muestra fechas generales, ciudad, alojamiento opcional, otra ciudad en lino y creación en cedro. Con una ciudad, heredar fechas y ocultar la cruz. Con varias, mostrar tramos y permitir quitar hasta volver a una. | Extender `BuilderSetupViewModelTests` con viaje de un día, rangos inválidos, cambios 1 → 2 → 1, límites activos y fechas contiguas. Conservar edición de pago. | P/P/P |
| K5.2 | Conservar sugerencias de ciudad, entrada manual, hotel y dirección. Desplegar alojamiento si ya hay datos o un error allí. Respetar capacidades de búsqueda, control de teclado y aislamiento del contexto. | Validar sugerencias con y sin conexión, cambio de ciudad durante la búsqueda y revocación. Ninguna consulta externa sin permiso. | P/P/P |
| K5.3 | Al guardar, validar antes de enviar y mantener el comportamiento autorizado del constructor. No descartar un borrador por un error. Cerrar vuelve al origen. Respetar edición temporal o Free persistente sin prometer duraciones fijas. | Simular éxito, error, respuesta perdida tras guardar, doble toque y reentrada. Reconciliar con el estado existente antes de repetir una escritura incierta. | P/P/P |

### K6 · Lectura ampliada y revisión transversal, vista 08

| ID | Flujo y condición de aceptación | Comprobación | I/A/N |
| --- | --- | --- | --- |
| K6.1 | Con texto grande, apilar los filtros, mantener accesibles el itinerario, la ciudad y la selección. Medir el alto real y permitir desplazamiento en paneles. No recortar ni encoger el texto para forzar una captura idéntica. | En ES/EN al 100 % y 150 % comparar 02 y 08. Abrir ambas fichas, cambiar de ciudad, volver y probar ancho estrecho. Usar la vista previa de la beta cuando esté disponible. | P/P/P |
| K6.2 | Localizar el recorrido completo en `AppResources.es.resx` y `AppResources.resx`, incluida la lectura de cantidades. Mantener el voseo en la propuesta española. Etiquetas accesibles para iconos, foco restaurado al cerrar, estado distinguible sin color y controles táctiles suficientes. | Revisar las ocho referencias, teclado, zonas seguras, desplazamiento y contraste sobre mapa claro y oscuro. Preservar ajustes del sistema. TalkBack excluido, sin activarlo. | P/P/P |

### K7 · Regresión y cierre del goal

| ID | Condición de aceptación | Evidencia | I/A/N |
| --- | --- | --- | --- |
| K7.1 | Revisar el diff final contra la base local. Mantener intactos el trabajo previo y las funciones de pago, el mapa completo, el PIN y las políticas de acceso. | Estado inicial y final, fuentes con huella, pruebas focalizadas y suite móvil, compilación Android Release. | P/P/NA |
| K7.2 | Recorrer las ocho vistas con datos sintéticos en Android y, si hay Mac y entorno disponibles, en iOS. Comparar resultados con los nodos aprobados. | Tabla por vista con plataforma, idioma, tamaño, resultado, captura saneada y diferencias. Registrar cualquier bloqueo de hardware o firma. | P/NA/P |

## Comprobaciones mínimas y registro

Ejecutar en la raíz y ajustar el filtro a las pruebas nuevas. En PowerShell conservar el código de salida de cada proceso. Usar la configuración habitual de beta para la prueba nativa.

```powershell
dotnet test tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj --verbosity minimal --filter "FullyQualifiedName~FreeMap|FullyQualifiedName~BuilderSetup|FullyQualifiedName~BetaTextPreview|FullyQualifiedName~Login|FullyQualifiedName~Paywall"
dotnet test tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj --verbosity minimal
dotnet build src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj -f net10.0-android -c Release --verbosity minimal
git diff --check
```

- Las pruebas móviles enlazan fuentes seleccionadas. Complementarlas con compilación XAML y comprobación real del mapa. Verificar el código que llega a la interfaz, además de las funciones auxiliares. Comparar en el mismo dispositivo el espacio despejado y la visibilidad de los puntos antes y después, con las dos escalas.
- Registrar en `docs/plans/una-tarde-en-kioto-validacion.md` el estado por ID, comandos, resultados, fallos previos, huella de las fuentes finales y SHA-256 del artefacto probado. Repetir las verificaciones afectadas si cambia el código. No guardar PIN, tokens ni datos personales.
- No instalar ni reinstalar en un teléfono personal sin autorización aplicable. Usar emulador aislado si está disponible. Si faltan equipos, dejar N en B con la prueba y el requisito exactos. No certificar la experiencia nativa desde tests, Figma o builds previos.
- Cerrar la implementación tras contrastar todos los IDs, corregir omisiones de alcance y documentar las limitaciones. Separar resultado de código, pruebas y validación física. Si una verificación esencial sigue pendiente, informar cobertura parcial sin declarar esa vista validada.
