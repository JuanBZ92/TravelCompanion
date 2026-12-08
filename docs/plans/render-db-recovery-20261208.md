# Recuperación de PostgreSQL en Render — 8 de diciembre de 2026

Petición: crear una base de reemplazo gratuita y ejecutar las migraciones para
recuperar la API. No incluye cambiar el plan a pago, borrar recursos ni publicar
código nuevo. La API y las referencias del Blueprint conservarán sus nombres.

| ID | Criterio | Comprobación | Estado |
|---|---|---|---|
| render-db-01 | Confirmar la ausencia de la instancia vencida y la versión de API activa. | Workspace original; listado PostgreSQL vacío; commit live `93ef1a473a9534751dc5516ab1a2587a780a5834`. | Comprobado |
| render-db-02 | Crear una instancia Free PostgreSQL 16 en Frankfurt, `travelcompanion-db-v3`. | ID `dpg-dcbtsb0m7kps73dek2ig-a`; Render asignó base interna `travel_companion_v3_0c9h`, Free, PostgreSQL 16, Frankfurt; vence 07/01/2027. | Comprobado |
| render-db-03 | Aplicar y verificar las migraciones del commit desplegado. | Build actual sin errores; hash de DLL registrado; exit 0, 47 tablas y 47 migraciones; última `20261004202020_AddDayPlanReplayReceipts`. | Comprobado |
| render-db-04 | Cambiar únicamente `DATABASE_URL` por la conexión interna nueva. | SHA live revalidada antes del cambio; otras 13 variables idénticas. | Comprobado |
| render-db-05 | Recuperar API con el mismo commit. | Deploy `dep-dcbtthcipgvc7389nang` live sobre SHA 93ef1a4; readiness 200; comprobaciones públicas y autenticadas correctas, sesión de prueba cerrada. | Comprobado |
| render-db-06 | Cerrar el acceso externo temporal y preservar secretos. | Sólo IPv4 de release /32 durante migración; cierre en `finally`; lectura posterior confirma `ipAllowList: []`. | Comprobado |

Al iniciar la recuperación, Render no listaba ninguna instancia PostgreSQL en el
workspace. No se ha borrado ninguna base durante esta tarea. No está disponible
el backup remoto documentado de octubre. La nueva instancia contiene únicamente el seed inicial;
no se certifica recuperación de usuarios, viajes ni catálogo anteriores.

Evidencia local: `artifacts/render-db-recovery-20261208` (ignorada por Git), con
manifiestos de fuentes, build, migración, configuración y comprobaciones remotas.
Las URLs con credenciales no se publican en documentación ni salidas de herramientas.

## Cierre

Los seis criterios quedaron comprobados. Se conservó el nombre lógico de la
instancia y se reflejó el nombre interno generado por Render en `render.yaml`.
El Blueprint valida y no se aplicó. La publicación posterior de la configuración
y la documentación en `main` fue autorizada expresamente. Su resultado se registra
en `artifacts/render-db-recovery-20261208/publish-result.json`. No hay cambios en
el código de la API ni en las migraciones.

La compilación API actual terminó sin errores; emitió diez avisos NuGet sobre
dependencias criptográficas ya existentes. No se modificaron paquetes ni código
de la API. Las 356 fuentes/configuraciones del manifiesto conservaron sus hashes
durante la compilación, las migraciones y la comprobación final. La DLL utilizada
y la SHA desplegada están identificadas en `migration-evidence.json`.

Las comprobaciones de salud, readiness, destinos y paquetes devolvieron 200;
recomendaciones sin sesión devolvió 401. El PIN de prueba configurado permitió
iniciar sesión: recomendaciones, bootstrap, discover y preferencias devolvieron
200. La agenda devolvió el 404 previsto para una cuenta sin viaje. La sesión de
prueba se cerró y la base continúa disponible con acceso externo deshabilitado.
