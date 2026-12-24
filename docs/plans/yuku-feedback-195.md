# YUKU · Mejoras de viaje, reservas y gastos

[Plan aprobado y prototipo interactivo](https://chatgpt.com/space/page_ea8a971505c48191b4799386d88752b9) · Revisión 16 · [Matriz de validación](yuku-feedback-195-validacion.md)

El objetivo es que un viajero pueda armar y consultar su itinerario por Japón, elegir lugares, ver reservas y vincular gastos. El mapa vacío y el cierre al cambiar el idioma se reportaron en iOS. Son los primeros dos problemas a resolver. La regresión cubre iOS y Android, en Free y con Pase.

## Orden de implementación del goal

Los 11 lotes conservan los números del feedback. P0 cubre los dos fallos que impiden usar la app en iOS. P1 reúne los cambios funcionales. P2 completa la revisión visual. Aplicar el diseño de referencia desde el primer cambio en cada pantalla.

Antes de editar código, registrar la rama, el commit y los cambios locales. Crear una matriz versionada con un ID estable por condición de aceptación, el flujo real, los archivos, la prueba y el resultado. Usar los números del feedback como prefijo y dividir los casos independientes. Identificar también las pantallas visibles para comparar el antes y el después.

| Lote | Prioridad | Feedback | Resultado verificable y dependencia |
| --- | --- | --- | --- |
| L01 | P0 | 16 | Cambiar de idioma en iOS sin que la app se cierre. Comprobar navegación y persistencia. |
| L02 | P0 | 02 | Abrir el mapa del viaje en iOS, cambiar de día y recuperar la vista tras reanudar. |
| L03 | P1 | 11, 12 | Ocultar Asistente y Diario. Acceder a Gastos desde la barra inferior. |
| L04 | P1 | 13, 14 | Tras L03, vincular actividades de todo el viaje y eliminar gastos sin controles superpuestos. |
| L05 | P1 | 01, 04 | Elegir destinos con al menos una recomendación accesible y guardar cada estadía con hora de entrada opcional. |
| L06 | P1 | 03, 09 | Con los hoteles de L05, abrir el establecimiento correcto y medir la espera de Google Maps. |
| L07 | P1 | 07a–c | Agregar desde la ficha con botones de día, franja, hora y reserva. Revisar y confirmar una sola vez. |
| L08 | P1 | 08 | Con L05 y L07, emitir un único aviso de reserva y cancelar los que queden obsoletos. |
| L09 | P1 | 10 | Con L05 y L07, buscar en todo Japón con Pase y agregar sin perder el contexto. |
| L10 | P1 | 05, 06 | Sobre L02 y L09, quitar números de recomendaciones y recorrer fichas superpuestas. |
| L11 | P2 | 15, 01–16 | Completar la revisión de todas las vistas visibles y repetir la regresión sobre los binarios finales. |

Si falta acceso a iOS, avanzar con el diagnóstico disponible, las pruebas automáticas y los lotes independientes. Mantener los dos P0 abiertos para validación nativa hasta contar con evidencia del iPhone.

## Alcance

### Crear el viaje y consultar el mapa

- **01.** En «Crear viaje», aplicar el mismo criterio al desplegable y al buscador. En Free, mostrar solo ciudades, pueblos y distritos con al menos una recomendación gratuita de YUKU publicada y vigente. Con Pase, mostrar destinos con al menos una recomendación de YUKU disponible para ese viajero, sea gratuita o de Pase. Al elegir «Tokio · Shibuya», conservar el distrito del viajero y las recomendaciones de Tokio.

- **02.** Corregir en iOS el mapa vacío al abrir un viaje armado. Mostrar el mapa y las paradas del día que tienen ubicación.

- **03.** Abrir «Ir al hotel» en Google Maps con el nombre y el identificador del establecimiento mediante `destination` y `destination_place_id`.

- **04.** Al guardar un viaje, incluir automáticamente en Reservas cada hotel seleccionado con sus fechas de entrada y salida. La selección cuenta como confirmación en YUKU, también para quien arma su propio viaje. El viajero no tiene que marcarlo de nuevo. La app no realiza gestiones con el hotel.

- **04a.** La hora de entrada al hotel es opcional. Sin ella, mostrar las fechas de la estadía en Reservas y dejar el aviso sin programar. Una hora interna que sirve para ordenar la agenda no cuenta como hora de entrada confirmada.

- **05.** Quitar el cuadro de selección de lugares superpuestos en Viaje y Explorar. Usar el zoom para distinguir puntos cercanos. Si siguen superpuestos al máximo, tocar el marcador abre directamente una ficha y deslizar horizontalmente permite recorrer las demás.

- **06.** Quitar la numeración de las recomendaciones.

- **09.** Medir la demora al abrir Google Maps y reducirla si es viable. La mejora de tiempo es opcional.

### Agregar planes y gestionar reservas

- **07a.** Desde el mapa, tocar un lugar, abrir su ficha y pulsar «Agregar al itinerario». Guiar al viajero con una elección por vez y botones de días, franjas y horarios sugeridos. Después elegir si ya tiene reserva y revisar un resumen editable. Solo «Confirmar» guarda la visita. Evitar pedir datos manuales en el recorrido habitual.

- **07b.** Con «Sin reserva», aceptar hora exacta o «Sin hora fija» dentro de Mañana, Mediodía, Tarde o Noche. Con «Con reserva», exigir fecha y hora. Si la persona eligió antes «Sin hora fija», pedir la hora conservando las demás elecciones. Desde una franja de Viaje, mantener fecha y momento editables y avanzar directamente al horario. En hoteles se aplica 04a.

- **07c.** Exigir fecha para agregar un restaurante al itinerario, incluso si se elige «Sin reserva».

- **08.** Programar un solo aviso por reserva con hora, sin ajuste manual. El plazo habitual es de 90 minutos antes del inicio. Si se guarda con menos de 90 minutos de antelación y todavía hay tiempo para avisar media hora antes, usar ese segundo plazo. No enviar un aviso inmediato por haber pasado el primer plazo. En hoteles usar solo la hora de entrada indicada y reprogramar o cancelar el aviso si cambia o se quita.

- **10.** Al agregar una actividad a cualquier franja con Pase, permitir buscar en todo Japón. Mostrar primero las coincidencias de la ciudad del día, sin excluir las de otros destinos ni exigir proximidad a una parada. En Free se conserva la selección gratuita para visitas y el buscador de hoteles independiente.

- **10a.** Con Pase, mostrar primero las recomendaciones de YUKU. Si hay coincidencias, ofrecer «Buscar en Google Maps» para consultar Google Places dentro del formulario y mantener la fecha y la franja. Sin coincidencias, consultar Google automáticamente. Conservar la selección gratuita para las visitas en Free.

### Simplificar la navegación y corregir gastos e idioma

- **11.** Ocultar temporalmente el Asistente, incluidos los accesos que abren el chat. Mantener disponibles las acciones de planificación que funcionan de forma independiente.

- **12.** Ocultar el Diario y sus accesos a recuerdos y fotos. La pestaña inferior pasa a llamarse «Gastos» y abre directamente esa sección. Mantener la navegación Viaje, Explorar, Gastos y Cuenta, con los permisos vigentes.

- **13.** Mostrar en «Actividad vinculada» todo el itinerario del viaje actual, incluidos los días pasados y futuros.

- **14.** Corregir el botón de borrado que queda flotando al abrir un gasto.

- **15.** Revisar y corregir la coherencia visual de toda la app que ve el viajero en Free y Pase, en modo día y noche. Incluir «Editar gasto», las demás pantallas, pestañas, formularios, selectores y ventanas que se abren sobre ellas. Seguir el Figma del revamp y respetar los cambios funcionales acordados en este plan.

- **16.** Corregir el cierre en iOS al cambiar de idioma. Aplicar la traducción en el momento y conservarla al volver a abrir la app.

## Recorrido propuesto para agregar desde el mapa

Ejemplo interactivo con un café ficticio de Kioto. Empieza al pulsar «Agregar al itinerario» en la ficha. Las fechas y horas ilustran las opciones. El ejemplo no modifica ningún viaje ni hace reservas reales.

1. **Día.** Destacar los días editables en los que se visita la ciudad del lugar. Ofrecer «Ver todos los días» para elegir otra fecha permitida. Si no hay coincidencias, mostrar directamente las fechas disponibles. Mantener el acceso a días pasados solo para consulta en este recorrido.

2. **Momento.** Mostrar las cuatro franjas con iconos y destacar la que mejor encaje por disponibilidad, duración y tipo de lugar. Permitir elegir otra. Una visita flexible no ocupa automáticamente toda la franja.

3. **Horario.** Ofrecer horas compatibles con la duración y los compromisos de ese día. Incluir «Sin hora fija» y «Elegir otra hora». Si no hay huecos adecuados, permitir cambiar de franja o día y conservar la opción flexible. Las sugerencias reflejan la agenda del viajero, sin garantizar disponibilidad del establecimiento.

4. **Reserva.** Preguntar «¿Ya tenés reserva?» con dos botones. En caso afirmativo, debe figurar la hora real de la reserva. Si falta, volver solo al paso de la hora. Registrar el dato no equivale a reservar en el establecimiento.

5. **Confirmación.** Mantener el lugar visible y mostrar día, franja, hora y reserva. Permitir cambiar cualquier elección, volver un paso o cerrar. Recalcular las opciones dependientes al cambiar de día o franja. Tras confirmar, mostrar la visita en el día elegido y conservar Deshacer.

## Qué sabemos del código actual

Revisión del commit `f1ab8e7` en `codex/yuku-japan-revamp`. La APK 195 corresponde a Android. Aún hay que identificar la compilación de iOS afectada y reproducir los fallos. Las propuestas técnicas de esta sección se validarán durante la implementación.

- **Destinos.** Filtrar primero el catálogo por los permisos de la sesión y después agrupar por localidad y distrito identificado. Cada distrito debe tener al menos una recomendación accesible dentro de sus límites. Una recomendación gratuita en otro distrito puede habilitar la ciudad, pero no ese distrito. Normalizar «Tokio», «Tokyo» y «東京» para evitar duplicados. Un registro geográfico puede ayudar a identificar nombres, pero no habilita destinos por sí solo.

- **Ciudad y distrito.** Hoy `CatalogSearch` filtra por el texto de la ciudad. Conservar «Tokyo» como ciudad de catálogo y Shibuya como distrito diferenciado. Distinguir localidades homónimas por prefectura cuando haya datos. Esta regla se limita al selector de «Crear viaje». Se mantienen la búsqueda independiente de hoteles, la búsqueda nacional de actividades con Pase y los marcadores bloqueados del mapa Free.

- **Hoteles.** En los viajes propios, `BuilderTripService` guarda el alojamiento por día. En los administrados, `YukuTripSyncService.Stays` agrupa noches consecutivas y excluye la jornada de salida. Se propone aplicar el mismo criterio en ambos y actualizar la estadía al editar el viaje. Volver al mismo hotel tras alojarse en otro genera una estadía distinta. Reintentar el guardado no debe duplicar ninguna.

- **Cómo llegar.** El identificador guardado para el hotel puede ser interno de YUKU. El enlace a Google Maps necesita un identificador de Google válido.

- **Visitas sin hora.** `TravelerItineraryService` ya permite guardar una actividad por franja mediante `PeriodOnly`. Probar que dos visitas flexibles y una reserva a las 16:00 puedan convivir en Tarde. Deben verse las tres, con hora solo en la reserva. La franja debe seguir admitiendo planes sin anunciarse como libre.

- **Avisos.** `ReservationReminderPolicy` hoy maneja varios plazos. Se propone guardar un único instante de aviso al confirmar una reserva o cambiar su horario. Reabrir la app, sincronizar o modificar una nota debe conservar esa decisión. Si ya se envió el aviso de 90 minutos, no corresponde otro a los 30. Verificarlo en la app, la API y el servicio de notificaciones.

- **Recomendaciones.** `DayNearby` hoy descarta lugares por distancia, duración, coordenadas y visitas ya incluidas. El catálogo sincronizado incluye los lugares disponibles del destino. Se propone buscar localmente, permitir repetir visitas y validar los horarios al confirmar. Para Google, hacer una consulta nacional limitada a Japón y conservar la ciudad real del lugar, incluso cuando difiera de la ciudad del día.

- **Prueba de búsqueda con Pase.** En un día de Kioto, buscar una actividad que exista en Kioto y Osaka. Las opciones de Kioto aparecen primero. Si hay coincidencias en YUKU, comprobar que Google solo se consulta al pulsar el botón. Repetir con una búsqueda sin coincidencias y verificar la consulta automática. Confirmar un lugar de Osaka y comprobar su ubicación al reabrir el mapa, sin cambiar la fecha ni el alojamiento.

- **Mapa.** `ExploreMapPanel` y `DayMapPanel` hoy abren un cuadro de selección. Probar dos cafés cercanos que se separan al ampliar y dos locales en el mismo edificio que conservan las mismas coordenadas. Al deslizar entre fichas en Free, un lugar bloqueado debe mostrar únicamente la ficha de Pase. Conservar el día, los filtros y el zoom al cerrar.

- **Funciones ocultas.** «Adaptar mi día», la personalización y «Un plan para ahora» pueden abrir el chat. Revisar cada acceso y el regreso desde otras vistas. Se propone usar dos interruptores independientes en el administrador web para Asistente y Diario, inicialmente apagados. Conservar los datos y respetar los permisos aunque se active un interruptor.

- **Gastos.** La API ya devuelve las actividades del viaje. El selector móvil limita la lista a la fecha del gasto. Se propone mostrar fecha y título para distinguir visitas repetidas, conservar la búsqueda y permitir desvincular sin cambiar la fecha del gasto. Verificar el acceso directo desde la pestaña y desde Viaje.

- **Coherencia visual.** «Vincular actividad» y «Moneda y presupuesto» usan una fila separada para cerrar. «Agregar o editar visita» todavía usa estilos distintos de «Crear viaje». Son indicios que se deben contrastar en pantalla con la cabecera de «Desglose de gastos» y los botones de «Crear viaje».

## Cobertura de la revisión visual

Usar como referencia el [revamp de YUKU en Figma](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=0-1), sus [comparaciones de día y noche](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=2-3) y el [sistema visual](https://www.figma.com/design/7SclI1126SC6TKnXmEYBcc?node-id=6-2). Los 23 marcos y las 12 comparaciones de `docs/plans/yuku-japan-revamp-cobertura.md` son el punto de partida. Completar la lista con las vistas accesibles desde la app actual.

- **Acceso y Cuenta.** Revisar bienvenida, PIN, desbloqueo, cambio de contraseña, Pase, ajustes, idioma, tema y mensajes de error.

- **Explorar y Viaje.** Incluir búsqueda y filtros, mapas, fichas, alta y edición del viaje, itinerario, propuestas, conflictos, detalle de reservas y formularios de horario. Revisar los accesos condicionales que sigan disponibles.

- **Gastos.** Incluir listado, alta, edición, borrado, actividad vinculada, moneda, presupuesto y desglose. Probar los accesos desde Viaje y Reservas, además de la pestaña principal.

- **Comprobación por vista.** Contrastar tipografía, colores, iconos, separación, títulos y cierre, acciones principales y teclado. Probar textos largos en español e inglés, estados de carga, error y vacío, modo sin conexión y vuelta al origen cuando correspondan.

- **Evidencia.** Registrar por pantalla y plataforma el modo de acceso, la referencia visual, las diferencias corregidas y las capturas de día y noche asociadas al binario. Identificar lo bloqueado o excluido y explicar el motivo. De Asistente y Diario solo se verifica que permanezcan ocultos y sin accesos rotos.

## Ejemplos de recordatorios

Para una cena a las 20:00, en la hora local del lugar, el plazo se calcula al guardar. Se propone incluir los límites exactos de 90 y 30 minutos en sus respectivos plazos. Si ya pasaron ambos, guardar sin aviso tardío.

| Hora de guardado | Tiempo restante | Único aviso |
| --- | --- | --- |
| 17:00 | 3 horas | 18:30 |
| 19:00 | 1 hora | 19:30 |
| 19:45 | 15 minutos | Guardar sin aviso tardío (propuesta) |

En una estadía registrada con suficiente anticipación, comprobar que el hotel figure sin hora y sin aviso. Al ingresar las 15:00, debe quedar un aviso para las 13:30. Si la entrada cambia a las 16:00, solo debe quedar el de las 14:30.

## Hipótesis para el diagnóstico

- **16 · Idioma en iOS.** La preferencia se guarda antes de actualizar la vista. `ChooseLanguageAsync` y `OnCultureChanged` pueden repetir el refresco. Revisar la traza nativa y la actualización de las pestañas al cerrar el selector antes de atribuirle el fallo.

- **02 · Mapa en iOS.** `DayMapPanel.UpdateMapVisibility` oculta el mapa cuando no tiene marcadores ni sugerencias abiertas. Distinguir entre datos sin coordenadas, fallo de inicialización de MapKit y error de navegación. La ausencia de la línea de la ruta no explica por sí sola el mapa vacío.

- **14 · Gastos.** `ExpenseEditorPage` fija la papelera al pie y abre el teclado automáticamente. Reproducir la superposición antes de elegir la corrección. Validar que se pueda cancelar o confirmar el borrado y que al volver al listado no quede ningún control flotante.

## Para la reactivación del Diario

Reparar la carga de fotos y rediseñar el flujo de recuerdos antes de volver a mostrar el Diario. Ambos trabajos quedan fuera de este objetivo.

## Pruebas de aceptación por lote

### L01 y L02 · iOS primero

Identificar la compilación de iOS que presentó el fallo, la versión del sistema y la secuencia de pasos si están disponibles. Reproducir con datos de prueba. En el Mac, ejecutar los recorridos en el simulador y comprobarlos en un iPhone con una compilación Release identificada. La CI actual solo comprueba que la app compile para el simulador.

- **L01.** Obtener el informe de cierre y el archivo de símbolos de la misma compilación si están disponibles. Probar español a inglés y de vuelta, cancelar el selector, suspender y reabrir, con y sin conexión y con y sin viaje activo. Cambian los textos y pestañas sin perder la sesión, la fecha ni el viaje.

- **L02.** En Viaje y Explorar, probar un día con coordenadas válidas, otro con datos mixtos, solo hotel y un día vacío. Verificar que MapKit se inicialice, se mida y encuadre los marcadores. Conservar en la lista los lugares sin posición. Si faltan pines, usar hotel o centro conocido de la localidad cuando exista. Ofrecer un estado útil, búsqueda o reintento si faltan datos o falla la carga, sin dejar una pantalla vacía ni mostrar el día anterior.

### L03 y L04 · Navegación y gastos

- **L03.** Comprobar que los accesos directos, los menús, las fichas y la navegación hacia atrás respeten las funciones ocultas. La planificación independiente y Gastos siguen disponibles según permisos. Verificar que desactivar una función no elimine contenido y que una sesión vencida no recupere permisos desde la caché.

- **L04.** Crear y editar gastos con actividades pasadas, de hoy y futuras, incluidas visitas repetidas. Abrir la lista con y sin gasto vinculado. Cambiar el vínculo sin alterar la fecha contable. Verificar teclado, desplazamiento, cancelar, confirmar y reintentar un borrado fallido. Probar que el gasto se retire una sola vez y que otro viaje no exponga sus actividades.

### L05 y L06 · Destinos, hoteles y navegación externa

- **L05 · Destinos.** Con datos de prueba, cargar una recomendación gratuita en Asakusa y una exclusiva de Pase en Shibuya. En Free deben aparecer Tokio y «Tokio · Asakusa», y quedar oculto «Tokio · Shibuya». Con Pase deben aparecer ambos distritos. Sin recomendaciones disponibles, el destino queda fuera en ambos modos. Comprobar la lista, la búsqueda por nombre y los alias.

- **L05 · Cambios de acceso.** Retirar la última recomendación gratuita, cambiar de cuenta o pasar de Pase a Free y comprobar que el selector se actualice sin reutilizar permisos anteriores. Probar sin red y con catálogo vacío. Distinguir un fallo de carga de una búsqueda sin resultados y ofrecer reintento. Conservar los destinos de los viajes ya guardados.

- **L05 · Estadías.** Guardar un viaje propio y consultar uno administrado. Probar noches consecutivas, cambio de hotel, regreso al mismo hotel, edición de fechas, eliminación y reintento. Mostrar entrada y salida sin duplicar la reserva ni sumar una noche el día de partida. Respetar las reservas administradas.

- **L06.** Con identificador de Google, verificar el nombre codificado y el destino en `https://www.google.com/maps/dir/?api=1&destination=NOMBRE&destination_place_id=PLACE_ID`. Si el ID es interno de YUKU, resolver la referencia de Google cuando exista. Sin ID válido, proponer nombre y dirección como alternativa. No enviar un ID interno como si fuera de Google. Probar con Maps instalado y con navegador, y conservar el día al volver.

- **L06 · Medición.** Registrar en el mismo dispositivo el tiempo desde el toque hasta la apertura externa y, por separado, hasta visualizar la ruta. Comparar varias ejecuciones en frío y en caliente, con GPS disponible, sin posición reciente y sin permiso. `OpenDirectionsAsync` espera la ubicación. Probar delegar el origen actual a Maps cuando proceda y respetar los orígenes elegidos. Documentar la comparación aunque no haya mejora.

### L07 y L08 · Itinerario y avisos

- **L07 · Alta guiada.** Recorrer mapa, ficha y alta desde Viaje y Explorar, con y sin reserva. Comprobar sugerencias para cuatro franjas, días en otra ciudad, fechas no editables, agenda sin huecos, varias actividades flexibles, hora personalizada y reserva sin hora. Cambiar una respuesta y verificar que se actualicen las siguientes sin perder opciones compatibles. Probar Atrás, cierre, cancelación, edición, restaurante sin fecha y error de guardado. Un doble toque o un reintento tras perder la respuesta de una escritura aceptada debe dejar una sola actividad.

- **L07 · Integración.** Adaptar `VisitTimeSheet` y reutilizar el cálculo de huecos de `DayAgenda` y las validaciones del editor y la API. Hoy tocar una hora puede guardar el plan directamente. En el recorrido nuevo, ninguna respuesta intermedia genera escrituras. No proponer fechas fuera de los permisos de Free ni reactivar accesos revocados desde la caché.

- **L08.** Comprobar en la política compartida, la API, el servicio de notificaciones y el teléfono los ejemplos de esta propuesta. Validar permisos denegados, zona horaria, aviso local y remoto, cambios de hora, cancelación, edición sin cambio horario y sincronización tras el aviso. Mantener los avisos independientes de cambio de ciudad. Verificar el texto «90 minutos» y su equivalente en inglés.

### L09 y L10 · Recomendaciones y mapa

- **L09.** Buscar desde cada franja, incluso sin paradas cercanas. Reutilizar el catálogo disponible sin conexión. Probar una visita repetida y otra cuyo tiempo estimado supere el hueco disponible. Incorporar en la app y en la API la consulta explícita a Google Places para Pase, acotada a Japón. Verificar resultados tardíos y cancelación al cambiar la consulta, la cuenta o el viaje. Si falla Google, conservar las opciones de YUKU y ofrecer reintento. Probar Free, Pase activo y Pase revocado, también en el servidor.

- **L10.** En Viaje y Explorar, verificar listas, mapa, fichas y etiquetas de accesibilidad. Quitar los ordinales de recomendaciones y conservar el orden de las paradas del itinerario. Probar zoom, desplazamiento horizontal de fichas, selección y regreso al mapa. Verificar las restricciones de Pase al pasar de un lugar a otro.

### L11 · Revisión y cierre

- **L11.** Conciliar las rutas y vistas realmente accesibles con la matriz visual. Corregir diferencias en los componentes comunes y revisar otra vez todas las vistas afectadas. Validar día, noche y cambio automático, español e inglés, estado de conexión, textos largos, navegación, teclado e iconos con descripción localizada y área táctil de al menos 48 dp.

- **Regresión.** Ejecutar pruebas específicas por lote, las suites de Mobile, Shared y API, la compilación del worker y las compilaciones Release de Android e iOS disponibles. Si cambia la persistencia, probar migraciones y reintentos sobre PostgreSQL aislado. Usar datos sintéticos, sin ventas ni mensajes a terceros.

- **Evidencia.** Registrar comandos, resultados, revisión de código, pruebas automáticas y ejecución nativa por separado. Identificar el commit o la huella de las fuentes, el binario, el dispositivo, el sistema, las capturas y los bloqueos. Repetir las verificaciones afectadas por cambios posteriores. Una revisión estática o un build exitoso no certifican el comportamiento en iPhone.

- **Límites de esta etapa.** Preservar el trabajo local y `main`. Usar PIN o contraseña en las pruebas, sin activar TalkBack, probar al 150 % ni cambiar ajustes del teléfono personal. Este objetivo se limita a implementar y validar. No incluye publicar en TestFlight, desplegar servicios ni modificar Figma.

## Objetivo para ejecutar una vez aprobado

Implementar L01 a L11 en la rama del revamp y cubrir los puntos 01 a 16 de este plan. Priorizar los dos fallos de iOS, mostrar en «Crear viaje» únicamente destinos con recomendaciones de YUKU accesibles para el viajero, al menos una gratuita en Free, guiar el alta con botones, conservar los límites de acceso de Free y Pase y completar la revisión visual de toda la app visible. Entregar la matriz por criterio y la evidencia de regresión. Corregir las omisiones dentro del alcance y separar cualquier validación nativa bloqueada. Dejar las fotos y el rediseño del Diario para su reactivación.
