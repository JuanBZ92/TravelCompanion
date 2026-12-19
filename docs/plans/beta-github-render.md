# Beta interna con GitHub Actions y Render

19 de diciembre de 2026. Seguimiento de [la beta HTTPS](beta-https-render.md) y [VERIFICACION_04](../../VERIFICACION_04.md).
La decisión de usar GitHub Actions reemplaza Azure Pipelines y la validación de Terraform como condición de publicación. Se conservan las comprobaciones de aplicación, datos y versión.

| ID | Flujo y criterio | Verificación | Estado inicial |
|---|---|---|---|
| GH-01 | GitHub recibe el candidato y comprueba el SHA publicado con permisos mínimos | Verificar eventos de rama y PR, permisos, dependencias fijadas y ausencia de credenciales de despliegue | Pendiente |
| GH-02 | Compilar API y Worker y ejecutar pruebas de API, Mobile y Shared | Revisar ejecución, TRX y omisiones | Pendiente |
| GH-03 | Validar PostgreSQL real, migraciones y concurrencia | Servicio temporal y pruebas relacionales incluidas, herramientas de respaldo compatibles | Pendiente |
| GH-04 | Compilar Android Release, perfil beta y simulador iOS | Revisar resultados separados y excluir el APK de ensayo de la distribución | Pendiente |
| GH-05 · REL-03 | Publicar validated-release solo tras controles satisfactorios | Cotejar SHA, rama, ejecución, DLL y migraciones SQL en el artefacto con el commit remoto | Pendiente |
| GH-06 | Desacoplar Azure y Terraform de la ruta de publicación | Revisar dependencias de CI, documentación y que no se modifiquen recursos heredados | Pendiente |
| GH-07 · REL-01/04 | Desplegar el candidato verificado en Travel Companion Beta sin modificar el entorno existente | Destinos y coste, respaldo, migración, aislamiento, salud, SHA real y procedimiento de retorno | Pendiente |
| GH-08 · MAP-01/02 | Verificar el mapa Free en el teléfono del titular | Repetir [la matriz de mapa](free-map-pins.md) y separar prueba física, laboratorio y beta remota | Pendiente |
