# Pines del mapa Free

| ID | Criterio y flujo | Verificación | Estado |
| --- | --- | --- | --- |
| FM-01 | Abrir una ciudad en Free. Distinguir las fichas gratuitas en azul con tilde y los pines con pase en rojo con candado. Priorizar las gratuitas cuando haya superposición. | Probar el estilo según el acceso, el orden y los recursos incluidos en Android. Revisar el mapa en un dispositivo. | Implementado y probado en lógica. Revisión nativa pendiente. |
| FM-02 | Tocar un pin y navegar con las flechas. Destacar en dorado solo la selección, conservar su símbolo y recuperar el estilo base al desplazarse o cerrar. | Probar ambas selecciones, navegación y cierre. Verificar los pines nativos. | Implementado y probado en lógica. Revisión nativa pendiente. |
| FM-03 | Entender los símbolos en el resumen en español e inglés, incluso con cero gratuitos. Conservar el estado sin lugares. | Comprobar textos, recuentos, recursos y compilación. Revisar tipografía grande en dispositivo. | Implementado y probado en lógica. Revisión nativa pendiente. |
| FM-04 | Al actualizar, cambiar de ciudad o de cuenta, usar el acceso vigente. Respetar la caché autorizada sin conexión. Mantener el estilo del mapa completo y los permisos existentes. | Probar cambios de acceso, sesión y caché. Comprobar el alcance de los cambios y la compilación. | Implementado y probado en lógica. Revisión nativa pendiente. |

## Evidencia del 16 de diciembre de 2026

- Base Git `ae7f96e71d93812bd15879f568bc8aa825e14914`. Huella de los 16 archivos nuevos o modificados en `src/TravelCompanion.Mobile` y `tests/TravelCompanion.Mobile.Tests`, `DF7CD2E94A20A3FDF9F798B8385C5B74B93F1D17418E89215B25C2095FFE65CE`. SHA-256 sobre las rutas ordenadas con un espacio y su SHA-256 en mayúsculas, unidas por LF, sin salto final, en UTF-8.
- FM-01 y FM-02. `FreeMapViewModelTests.Free_markers_stay_above_pass_markers_and_selection_keeps_the_access_symbol` comprueba la prioridad y los símbolos al seleccionar, navegar y cerrar. El mapa completo sigue usando los marcadores originales. El mapa Free toma la decisión desde el acceso del marcador.
- FM-03 y FM-04. Pruebas en español e inglés, estado vacío y cambio de acceso en `FreeMapViewModelTests`. Pruebas de caché, reintento sin conexión y cambio de contexto en `FreeMapStoreTests`. Pasaron las 29 pruebas específicas de mapa y las 740 de la suite móvil. Ninguna omitida.
- Android Release 1.0 (155), firma de pruebas verificada, SHA-256 `CE64D8B58E57683307A88255B044BD5D2E2B7C92F4F9ADA17C2D17C2CE1F0569`. Los cuatro PNG están presentes en las cinco densidades de la APK. Se revisó cada ícono por separado. La URL del ensamblado apunta a la API de producción.
- Compilación administrada de iOS con destino Compile y DesignTimeBuild. Falta `StoreKitBridge.xcframework` para compilar la app completa. Sin prueba de Mac Catalyst.
- No hay dispositivo conectado ni emulador configurado. Faltan la revisión visual de superposiciones y del tamaño de letra ampliado, la navegación táctil, la recarga sin conexión y el cambio de ciudad en un dispositivo. No se ejecutó TalkBack.
