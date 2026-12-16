# Webhook del catálogo de Yuku

La [selección vigente de lugares y acceso Free](yuku-catalog-visibility.md) reemplaza el criterio inicial de publicación por estado. La evidencia de abajo corresponde al ensayo anterior.

| ID | Cambio | Verificación | Estado |
| --- | --- | --- | --- |
| WH-01 | Supabase avisa los cambios publicables por HTTPS con firma. Omite campos privados y cambios internos. | SQL local con una cola simulada, altas, ediciones, descartes, reactivación y transacciones revertidas | Verificado localmente |
| WH-02 | TravelCompanion procesa cambios fuera de orden por lugar, conserva identidad y resiste repeticiones. | PostgreSQL, firma HTTP, conflictos y carreras entre el respaldo y los avisos | Verificado localmente |
| WH-03 | Un solo respaldo al día corrige envíos perdidos. | Programación, repetición completa, retirada del horario anterior y baja explícita | Verificado localmente |
| WH-04 | Activación controlada por un administrador con Vault y reversión. | Guía para Manu, verificación previa y desactivación sin cambios de producción | Verificado localmente |

SignalR queda para una segunda fase. Se mantiene la sincronización móvil actual.

## Validación del 15 de diciembre de 2026

- WH-01. Prueba local en PostgreSQL 17 con pgcrypto real y sustitutos de Vault, Cron y la cola HTTP. Se probaron un usuario sin acceso a los secretos, firma HMAC, estados pendientes, datos malformados, campos privados, un lote de 201 cambios, transacción revertida y pérdida de la clave. En este último caso el Curador pudo guardar la edición y emitió el aviso esperado.
- WH-02. Se aplicaron 50 migraciones en un PostgreSQL temporal y pasaron las 613 pruebas de API. La solicitud generada en SQL se reprodujo en Kestrel local usando el cuerpo JSON y las cabeceras firmadas. Una alteración recibió 401. Alta, edición, baja, repetición y cambios fuera de orden recibieron 200 con los contadores esperados. La API conserva las identidades y el flujo de permisos ya comprobado para las búsquedas y el mapa.
- WH-03. Las 674 fichas con identificador de la copia real se adaptaron al esquema local de prueba. Se recibieron siete solicitudes de alta y siete de respaldo, sin modificaciones ni duplicados en la segunda pasada. Con un ejemplo ficticio el repaso recuperó una reactivación omitida. Se verificó una sola programación diaria, incluso al activar dos veces. El flujo anterior de GitHub Actions se retiró del trabajo local. También pasaron las cinco pruebas del publicador Python anterior.
- WH-04. Se probó la desactivación local de los dos disparadores y el trabajo programado. La [guía de activación](../yuku-catalog.md) remite a los scripts y a la guía de Manu en su repositorio. Continúan pendientes la confirmación de los estados y textos públicos, comprobar el esquema real, las extensiones y permisos del proyecto, el ensayo con Supabase real y la autorización para publicar. No se modificó el móvil ni se ejecutaron pruebas nativas en esta fase.

## Identificación

Se calculó el SHA-256 de las rutas y contenidos modificados y nuevos respecto de cada HEAD con el método del [plan inicial](yuku-catalog-sync.md). El ámbito de esta fase incluye src/TravelCompanion.Api y tests/TravelCompanion.Api.Tests en TravelCompanion, y scripts en Yuku.

| Entrada | Identificador |
| --- | --- |
| TravelCompanion base | `236c45f261a9dad63a9d4e53e382c59aac39ff5b` |
| Cambios de API y pruebas, 23 archivos | `3B5EAFA1EB42B1E00FBF828BEDA6080F48E4AA6BC4138CB809922EDB4DAEE03B` |
| TravelCompanion.Api.dll | `2B3ED947496260B036E34626FB18E747A353358486756685606277F7DAFB91EA` |
| TravelCompanion.Api.Tests.dll | `7012E529397ECAEF86A88EB0457105ED03A6D2CC8A70EE501941C9A4785FB9AB` |
| Yuku base | `7ea94cc25560574812b22d67cf61ce53e8ed75e4` |
| Cambios de scripts, 10 archivos | `916E65C52554EECEEB1DAF044C7C493399CFC138ED0794756CF8E301719127F8` |
| Catálogo de Yuku | `93B4C16B5D0CD83ABEC464271B5186CE5A2F4A23A6A250DB373E0B92920F24A9` |
