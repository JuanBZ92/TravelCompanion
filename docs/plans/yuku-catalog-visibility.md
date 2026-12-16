# Publicación y acceso gratuito del catálogo de Yuku

| ID | Flujo | Comprobación | Estado |
| --- | --- | --- | --- |
| VIS-01 | Supabase y respaldo | Las cuatro combinaciones de en_app y free, cambios de marca y omisión de campos internos | Verificado en PostgreSQL local y Python |
| VIS-02 | Recepción | Ocultar y reactivar sin duplicar, evitar que una versión vieja reactive un lugar, conservar reservas y permisos | Verificado en la API local |
| VIS-03 | Mapa Free | Pines abiertos y bloqueados en la posición del catálogo, sin radio ni ficha bloqueada, sin pines retirados | Verificado en API y lógica móvil |
| VIS-04 | Acceso al contenido | Búsqueda, detalle, catálogo, planificación, Hoy y edición con acceso gratuito y completo | Verificado en pruebas de API |
| VIS-05 | Cliente móvil | Aviso al tocar un pin bloqueado, textos ES/EN, cambios de selección, caché y compilación Android | Compilado y probado en lógica móvil. Pendiente en dispositivo |
| VIS-06 | Entrega | Documentación, paquete SQL actualizado, pruebas y límites de la comprobación en Supabase | Paquete verificado. Activación pendiente |

Los ensayos de escritura son locales. El usuario facilitado para Supabase permite solo consultas de lectura.

## Evidencia del 16 de diciembre de 2026

- VIS-01. En `yuku-japan-web` se consultaron el esquema, permisos y recuentos, sin modificar datos. Hay 2.951 filas, 354 publicables con `en_app` y ninguna con `free`. Una vez sincronizadas, las fichas publicadas de las ciudades habilitadas se ofrecen como pines bloqueados en Free. El estado editorial ya no selecciona fichas.
- VIS-01 y VIS-02. El ensayo local de PostgreSQL 17 probó los disparadores, el repaso diario y los lotes con pgcrypto y simulaciones de Vault, Cron y entrega HTTP. La pérdida de la clave provoca un aviso esperado. Se revirtió la transacción. Pasaron 6 pruebas Python. En el PostgreSQL de prueba de TravelCompanion se aplicaron las migraciones, incluida `20261216113758_AddFreePreviewSelection`. El modelo de EF coincide con la última migración.
- VIS-02 a VIS-04. Pasaron 615 pruebas de API y 109 compartidas. `YukuCatalogTests`, `FreeMapEndpointTests` y `DistancePolicyCharacterizationTests` comprueban el cambio de marca, coordenadas, orden, identidad, permisos, bajas, reactivación y entregas antiguas. `FreeBuilderTrialTests` incluye búsqueda, detalle y sugerencias de Google simuladas. El planificador conserva las restricciones alimentarias y de contenido.
- VIS-05. Pasaron 735 pruebas de lógica móvil. `FreeMapViewModelTests` y `FreeMapStoreTests` comprueban la selección bloqueada, su retirada al sincronizar y el descarte de mapas antiguos. Se revisaron las cadenas en español e inglés. Android Debug compiló sin errores ni advertencias. ADB no detectó un dispositivo y no había emuladores configurados. Quedan sin validar en pantalla el mapa, el aviso, el cambio de ciudad y de sesión, la pérdida real de red y la accesibilidad con fuentes ampliadas. No se ejecutó TalkBack.
- VIS-06. Se comprobaron los cinco archivos del [paquete actualizado](../../outputs/Yuku-TravelCompanion-webhook.zip) contra sus originales. Sustituye el paquete anterior. La [guía](../yuku-catalog.md) explica el despliegue. Queda pendiente instalar la API y las migraciones en el entorno acordado, configurar Vault y activar los disparadores y Cron con un administrador de Supabase. Los ensayos locales no certifican la entrega en producción.

## Identificación

Se aplica el [método del resumen SHA-256](yuku-catalog-sync.md) a `src` y `tests` de TravelCompanion y a `scripts` de Yuku. Los cambios finales de textos móviles no afectan al código de la API ni de los contratos compartidos.

| Entrada | Identificador |
| --- | --- |
| TravelCompanion base | `236c45f261a9dad63a9d4e53e382c59aac39ff5b` |
| TravelCompanion, 60 archivos | `BE4D773098C8B562970553B876ADBBF61893D3C86B3EEE3663249DF659878500` |
| API | `E4CF92C28F3F38651DC43A2C584D474C8FFCA252A3E7BBFD760EE14612CD895E` |
| Pruebas API | `B3257922758D36F01D3BC7717985A40EFCE76510FE2CFD6977C54A7E69F0EE81` |
| Pruebas móviles | `0FA4178E1AC02EAE75F433EB93E4E8FFD6A918B82338FE36EB9F98D561B1320B` |
| Pruebas compartidas | `912FB38A56FCFB78D3FB377468A06035349D89872C91494063B4C116911B5ED5` |
| APK Android Debug firmado | `B9F6DC687C836B086308CB45B6201347C18C4BF19B727B4BEAF025D191EB95B6` |
| Yuku base | `7ea94cc25560574812b22d67cf61ce53e8ed75e4` |
| Scripts Yuku, 10 archivos | `C4326F3089042684A7613D49C059FED2EE962DAC2F68D632B2702540B50D5CC0` |
| Paquete ZIP | `15C9E4F6492A5246AFB64C286C5F65B6FAD7FE5A159C5CF2C89D84816241B47C` |
