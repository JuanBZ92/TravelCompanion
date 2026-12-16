# Catálogo compartido con Yuku

La [selección vigente de lugares y acceso Free](yuku-catalog-visibility.md) reemplaza el criterio inicial de publicación por estado. La evidencia de abajo corresponde al ensayo anterior.

La integración cubre recomendaciones de Japón para los modos de acceso actuales. Los viajes y las reservas mantienen su propio ciclo de publicación. Quedan fuera SignalR y la activación en producción.

| ID | Flujo | Comprobación | Estado |
| --- | --- | --- | --- |
| YC-01 | Catálogo de origen | Revisar el repositorio de Manu, contar tipos, verificar identidad, coordenadas y hoteles | Verificado en la copia del repositorio |
| YC-02 | Extracción y envío | Combinar catálogo y aprobaciones del Curador, omitir privados, bajas explícitas y automatización desactivada por defecto | Verificado localmente con lectura simulada |
| YC-03 | Recepción | Firma independiente, fecha, tamaño, validación y errores sin cambios parciales | Verificado en HTTP local |
| YC-04 | Persistencia | Alta inicial, actualización sin duplicados, repetición, orden, concurrencia, migración y versiones de caché | Verificado en PostgreSQL local |
| YC-05 | Protección de datos | Accesos, lugares manuales, archivo y reactivación, itinerarios, favoritos y reservas | Verificado en API y por identidad estable |
| YC-06 | Consumo | Mapa, búsquedas, hoteles descargados, recomendaciones del asistente y sincronización móvil | Verificado en API y lógica móvil |
| YC-07 | Entrega | Carga local del catálogo real, pruebas de ambos proyectos, compilación Android e instrucciones de activación | Verificado localmente y documentado |

## Evidencia local del 15 de diciembre de 2026

- YC-01. En la copia de Yuku hay 725 fichas. De ellas, 674 tienen identificador de Google y coordenadas, distribuidas en 42 valores de ciudad. Incluyen 366 restaurantes, 119 cafeterías, 29 bares, 103 lugares, 42 comercios y 15 mercados. Se excluyeron 51 fichas incompletas. La copia no contiene hoteles publicables. Los tres hoteles del mapa privado de viajes quedaron fuera.
- YC-02. Pasaron cinco pruebas de Python sin dependencias externas. Cubren la copia real, la paginación simulada, los estados y campos públicos, un descarte de marcador sin ID, la firma y los reintentos. El archivo de GitHub Actions se verificó con YamlDotNet, incluidas rutas, frecuencia, permisos y referencia de checkout. La herramienta actionlint no estaba instalada. GitHub Actions y la lectura real de Supabase siguen sin ejecutarse.
- YC-03 y YC-04. En una base aislada se aplicaron las 49 migraciones. El emisor Python envió 674 lugares a Kestrel. PostgreSQL conservó 674 identificadores únicos y 674 claves externas únicas del archivo. La segunda carga no modificó fichas, el reintento exacto se reconoció, dos altas ficticias permitieron probar edición, baja y reactivación. Un envío conflictivo recibió 409. Las pruebas de la API cubren solicitudes simultáneas, firma incorrecta, formato inválido, tamaño, versiones de catálogo y ausencia de cambios pendientes del modelo.
- YC-05. Las pruebas de YukuCatalogTests y BilingualCatalogTests cubren adopción de importaciones antiguas, protección de fichas manuales y paquetes, no reactivación desde Excel, señal de guardado, reserva asignada en Hoy y conservación del GUID. La copia móvil guarda favoritos por GUID. El ensayo del catálogo aislado dejó cero viajes y reservas.
- YC-06. Las pruebas HTTP consultaron búsqueda, bootstrap, discover, Hoy y estado de sincronización. Se verificaron marcadores del mapa gratuito y candidatos del planificador del asistente sin invocar un modelo externo. Se comprobó la búsqueda local de un hotel ficticio y la conservación de una actualización pendiente al reiniciar. No se probó la interacción física del móvil ni una pérdida real de conectividad.
- YC-07. Pasaron 611 pruebas de API, 733 de lógica móvil y 109 compartidas sin omisiones. La compilación Android terminó sin errores ni advertencias. ADB no detectó un dispositivo. No se ejecutó TalkBack. Se incluyen [instrucciones de activación](../yuku-catalog.md). La prueba con permisos reales de Supabase y GitHub, la revisión en dispositivo y el despliegue quedan fuera del cierre local.

## Identificación de la ejecución

El resumen SHA-256 de cambios se calcula usando los archivos modificados respecto de HEAD y los nuevos sin ignorar, ordenados por ruta relativa. Cada línea contiene ruta, espacio y SHA-256 en mayúsculas de los bytes locales. Se unen con LF sin salto final y se calculan los bytes UTF-8. TravelCompanion incluye src y tests. Yuku incluye scripts y .github.

| Entrada | Identificador |
| --- | --- |
| TravelCompanion base | `236c45f261a9dad63a9d4e53e382c59aac39ff5b` |
| Cambios de TravelCompanion, 27 archivos | `440EFC11B9F79271B4A5F85913FA03474B4C15E80A0CB0FA04CB92A9FC76C747` |
| Yuku base | `7ea94cc25560574812b22d67cf61ce53e8ed75e4` |
| Cambios de Yuku, 5 archivos | `51C6427C4E88D8BA14AE7679BF477163B4753DE5C841ED7F399D2311894D1B78` |
| Catálogo de Yuku | `93B4C16B5D0CD83ABEC464271B5186CE5A2F4A23A6A250DB373E0B92920F24A9` |
| TravelCompanion.Api.dll | `6688D2540097A5C8F79A1DCF7D9C0D4B2230821F48BAC70CE167ECA7FB9A04B9` |
| TravelCompanion.Api.Tests.dll | `09DBF8D8BEABC716EDC4AA3EA8CBCD5BCD9F3BAD0896140AA6000266278AB4DE` |
| TravelCompanion.Mobile.Tests.dll | `1E941981BEEF7DAFD5BAFD9A2AF9F306B0D2A8C6A426791EEED3126995730730` |
| TravelCompanion.Shared.Tests.dll | `912FB38A56FCFB78D3FB377468A06035349D89872C91494063B4C116911B5ED5` |
| APK Android firmado de depuración | `250066E8C4E9AB16FD16E1691801854770FBC219A6B41EFB4AD00A4E45AB4890` |
