# Crear itinerario: formulario y sugerencias — 16 de octubre de 2026

Alcance solicitado: retirar el botón «Hoteles y más ciudades», mostrar el
formulario completo desde el inicio, dejar las ciudades nuevas vacías y mantener
las sugerencias de hoteles accesibles con el teclado abierto. Se conserva la
acción para agregar ciudades y la edición de los viajes guardados.

| ID | Criterio de aceptación | Flujo de producción y comprobación | Implementación | Verificación automática | Verificación nativa |
|---|---|---|---|---|---|
| setup-01 | No aparece el botón «Hoteles y más ciudades». | `BuilderSetupPage.xaml`: creación y edición sin el desplegable. | Implementado: retirados botón y estado del desplegable. | XAML y compilación Android comprobados. | Pendiente |
| setup-02 | Fechas por ciudad, hotel, dirección y agregar ciudad están visibles desde el inicio. | `BuilderSetupPage.xaml`: apertura, regreso y edición sin estado de expansión. | Implementado: campos y acción siempre visibles. | Bindings revisados y Android compilado. | Pendiente |
| setup-03 | Cada ciudad nueva empieza vacía; las ciudades y hoteles guardados se conservan. | `BuilderSetupViewModel`: carga vacía, agregar ciudad, validar y cargar viaje existente. | Implementado: ciudad vacía al crear o agregar; edición conservada. | Cinco casos sobre el ViewModel y store reales: alta, agregar, edición y validación de ciudad vacía/espacios sin petición de guardado. | Pendiente |
| setup-04 | Escribir un hotel muestra sugerencias seleccionables por encima del teclado. | `BuilderSetupPage` y `SuggestionInputScroller`: foco, teclado, resultados asíncronos, selección, cierre y varios segmentos. | Implementado: espacio inferior temporal, reajuste al llegar resultados y restauración al perder foco/salir. | Diez casos de desplazamiento, revisión del ciclo de layout y Android compilado. | Pendiente: falta comprobar el teclado en la pantalla real. |

La revisión incluye navegación y cancelación, estados sin resultados/error,
catálogo local sin conexión, textos largos, ES/EN y controles accesibles de al
menos 48 dp. No se modifican permisos, contratos ni datos de viajes. Se conserva
la configuración del teléfono; se utiliza PIN si la app de revisión lo solicita.
TalkBack queda excluido por preferencia explícita del usuario.

## Comparación final y evidencia

Los cuatro criterios tienen implementación. La descripción de creación se ajustó
en español e inglés al formulario visible. Se conservan el catálogo local, la
búsqueda remota autorizada, la selección de hotel y la cancelación al salir.
Los controles de quitar ciudad y las filas de hotel tienen un mínimo de 48 dp.
El scroller también se utiliza en el editor de actividades: el espacio adicional
es temporal y se restaura al perder foco o cerrar esa pantalla.

- Suite móvil final: **731/731**, sin fallos ni omisiones, cero avisos. Incluye
  los cinco casos del formulario y los diez del cálculo de desplazamiento.
- Android Release ARM64 QA161: compilación correcta, cero errores. Permanecen
  202 avisos de bindings con `Source`, cuya compilación está desactivada
  intencionadamente por las reglas del proyecto.
- XAML válido, `git diff --check` correcto y manifiesto de 443 fuentes/configuraciones
  sin cambios entre la validación y la comparación final.
- APK `Yuku-QA161.apk`, paquete `com.yuku.travelcompanion.plannerpaidreview`,
  versión 161, instalada mediante actualización conservando datos. SHA-256:
  `AA8CED4403AEA449FEDC8AB689FE379257E087AAE9B0C0573FE9A13F40842D74`.
- Evidencia local ignorada por Git: `artifacts/itinerary-setup-20261016`, con
  manifiesto de fuentes, TRX, logs de compilación, metadatos de APK y estado QA.

La revisión nativa llegó hasta instalar QA161 e iniciar sesión con PIN en una
cuenta sintética contra la API local. Se detuvo cuando se rechazó la acción de
abrir «Opciones del viaje». Esto no acredita todavía la pantalla del formulario,
las sugerencias con teclado, su selección, navegación/cancelación, offline,
errores/reintento, textos largos ni fuentes ampliadas. No se certifican esos
recorridos mediante los tests de lógica. No se modificaron densidad, escala de
fuente, modo oscuro, rotación ni el idioma de la app; TalkBack no se ejecutó.
La aplicación habitual y los viajes del usuario no se modificaron.

La API local utilizada ya estaba iniciada antes de esta tarea y se conservó.
Se inició su PostgreSQL sintético para la comprobación. El intento de detener
PostgreSQL devolvió error y su cierre no quedó confirmado; el estado exacto y
la instrucción de cierre están en `backend-qa-state.json`. No se borraron datos.

## Validación antes de publicar en main — 23 de octubre de 2026

Se repitió la validación de las fuentes actuales para publicar los cambios
pendientes del formulario. Las **731 pruebas móviles** pasaron, sin fallos ni
omisiones. Android Debug `net10.0-android` compiló correctamente. Los manifiestos
antes y después de ambas comprobaciones contienen las mismas **443 fuentes y
configuraciones**, sin cambios de hash. La revisión del diff no encontró nuevas
referencias al desplegable retirado ni cambios de permisos o contratos.

La evidencia actual está en `artifacts/publish-main-20261023`: TRX, logs,
manifiestos de fuentes y `mobile-validation.json`. La APK de compilación es
`android/bin/TravelCompanion.Mobile/debug_net10.0-android/com.yuku.travelcompanion.app-Signed.apk`,
versión 155, SHA-256
`85B0A1E99A872A5EDFB732C4C62E7D4A675472915CC0D3A52AB0AAC6E5499B17`.
No se instaló esa APK ni se repitió la revisión nativa. Los cuatro criterios
mantienen su verificación nativa pendiente. La evidencia QA161 del 16 de octubre
es histórica y su carpeta original no estaba disponible en este checkout.
