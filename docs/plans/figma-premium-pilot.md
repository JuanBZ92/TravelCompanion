# Piloto de diseño Premium de TravelCompanion

Referencia de la app Android en español en `18ca90c`. Se usa un viaje ficticio por Japón.

| ID | Entrega o flujo | Comprobación | Estado |
| --- | --- | --- | --- |
| FIG-01 | Cuenta y carpeta elegidas | Equipo Professional, cuenta del proyecto con licencia Full, tres archivos creados en la carpeta indicada | Verificado |
| FIG-02 | App actual | Cinco marcos de 412 × 892 con 145 capas de texto y 21 instancias | Verificado en Figma |
| FIG-03 | Design System | 16 estilos de texto, variables de color y medida, 25 componentes incluidos 14 iconos | Verificado en Figma |
| FIG-04 | Laboratorio | Componentes locales independientes, copia de Hoy y variante Jardín de Kioto | Verificado en Figma |
| FIG-05 | Hoy | Próxima actividad en Gion Karyo y desplazamiento vertical | Verificado en Figma |
| FIG-06 | Itinerario | Día 13 de noviembre con bloques y reserva de las 12:30 | Verificado en Figma |
| FIG-07 | Actividad | Kiyomizu-dera con descripción y acceso al mapa | Verificado en Figma |
| FIG-08 | Mapa | Mapa de Kioto con diez marcadores, selección y ficha del templo | Verificado en Figma |
| FIG-09 | Reserva | Cena a las 19:30, dirección, notas y confirmación ficticia | Verificado en Figma |
| FIG-10 | Acceso de Manu | Tres invitaciones verificadas en Figma, edición del laboratorio y lectura con comentarios de las referencias. La carpeta se limita a invitados | Enviadas. Pendientes de aceptación y de comprobar la licencia de Manu |
| FIG-11 | Ciclo con el asistente | Codex recuperó el color verde, la cena y la acción de ruta. Actividad y acciones corresponden a la tarjeta HasFocusItem de SchedulePage.xaml | Verificado con la cuenta del proyecto. Pendiente desde la cuenta de Manu |
| FIG-12 | Fidelidad nativa | Comparar en Android con el mismo estado y versión | Pendiente por falta de teléfono o emulador |
| FIG-13 | Publicación del Design System | Biblioteca del equipo agregada a App actual con 81 variables, 16 estilos y 25 componentes publicados | Verificado en Figma |
| FIG-14 | Vínculos de App actual | 21 instancias, 33 variables distintas y 13 estilos usados en la página apuntan a la biblioteca. Las cinco capturas de 412 × 892 coinciden píxel por píxel con las anteriores | Verificado por clave de origen y comparación de píxeles |
| FIG-15 | Paleta de Manu | Siete variables locales, modos Prueba y Original, muestras y vista previa. Todas las instancias, variables y estilos aplicados en la página son locales | Verificado en Figma |
| FIG-16 | Aislamiento | Prueba temporal de los siete colores. El fondo pasó a #E2EFE9 en las cinco vistas y Jardín de Kioto. La referencia de Hoy, App actual y el color Mist de Design System conservaron #F8F3ED | Verificado tras restaurar los siete valores |
| FIG-17 | Guía para compartir | Tres páginas, 20 enlaces, siete nombres y valores de color, alternativas con Claude y Codex y opción de borrador personal | Verificado por renderizado, extracción de texto y contraste de destinos con Figma |
| FIG-18 | Guía de variables para Manu | Iniciar con la IA de Figma, ubicar Prueba y Original, ver una modificación en vivo, revertirla y compartir una copia | PDF revisado. Se confirmó en Figma que las cinco vistas y la vista previa usan Prueba. El ejemplo de chat no se ejecutó desde la cuenta de Manu |

## Biblioteca y paleta independiente

- [Design System](https://www.figma.com/design/1bZoNAqoh6QrnOz2M97hb2) · versión `2433187071572773550`. Publicar los cambios aprobados y aceptar la actualización en App actual.
- [App actual](https://www.figma.com/design/0x1NOEJ21wRQBrMfnRhC47?node-id=4-2) · versión `2433185951677064462`. Se conservó la página de componentes locales previa. Para nuevas vistas, usar la biblioteca publicada.
- [Paleta de Manu](https://www.figma.com/design/UrNtpLRb8BykHJNLQZupsb?node-id=17-342) · versión `2433191667723733670`. Para agrupar los tonos de las vistas se unificaron los colores de texto, acentos, tarjetas y bordes en el Laboratorio. [Hoy · Referencia](https://www.figma.com/design/UrNtpLRb8BykHJNLQZupsb?node-id=8-253) mantiene la apariencia inicial. La colección local está excluida de publicación.
- [Guía de Manu](../../outputs/Guia-Figma-Manu.pdf) · SHA-256 `0d02c80f10fc4c89cacd70449094d1888d137422684bc5b63ea12e1095da38d6`. La prueba usó la cuenta del proyecto. El acceso efectivo de Manu sigue pendiente de verificación.

## Evidencia del piloto

- [App actual](https://www.figma.com/design/0x1NOEJ21wRQBrMfnRhC47) · versión `2433178684027233897`.
- [Design System](https://www.figma.com/design/1bZoNAqoh6QrnOz2M97hb2) · versión `2433177966239036104`.
- [Laboratorio](https://www.figma.com/design/UrNtpLRb8BykHJNLQZupsb) · versión `2433179092602660198`. [Propuesta](https://www.figma.com/design/UrNtpLRb8BykHJNLQZupsb?node-id=8-317) y [guía de trabajo](https://www.figma.com/design/UrNtpLRb8BykHJNLQZupsb?node-id=8-441).

La carpeta del piloto muestra los tres archivos. Al enviar las invitaciones, la administración de Figma solo mostraba la licencia Full del propietario. La comprobación de extremo a extremo desde la cuenta de Manu requiere que acepte la invitación, tenga acceso de edición efectivo y conecte su asistente a Figma.

La comparación de las cinco vistas se hizo entre el código de la app y las imágenes renderizadas en Figma. Se comprobó que la referencia conserva el fondo crema de la tarjeta y la propuesta aplica el verde únicamente en la copia. La tipografía serif del sistema se representa con Noto Serif. La cartografía vectorial usa [OpenFreeMap](https://openfreemap.org/), © [OpenMapTiles](https://www.openmaptiles.org/) y datos de [OpenStreetMap](https://www.openstreetmap.org/copyright). Los marcos representan estados de pantalla con ejemplos estáticos. La verificación con lector de pantalla está excluida por preferencia del usuario.
