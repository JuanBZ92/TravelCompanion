# Beta HTTPS en Render y mapa Free en Android físico

**Actualización del 19 de diciembre.** [GitHub Actions y Render](beta-github-render.md) reemplaza el control de Azure y Terraform de la ronda inicial. La evidencia de laboratorio de abajo conserva su fecha original.

Seguimiento de [VERIFICACION_04](../../VERIFICACION_04.md) · 17 de diciembre de 2026.
Punto de partida `b63a09f49ab51fe7f69bb11011678a900fdb2670` más el candidato 04 local.
Alcance de esta salida: ensayo interno con datos sintéticos, sin ventas, envíos ni Places de pago.
Free entra por «Crear viaje» sin cuenta. Los cuatro accesos privados son descartables.

## Criterios antes de la ejecución

| ID | Flujo y condición | Verificación específica | Estado inicial |
|---|---|---|---|
| H01 · REL-01 | API InternalBeta y PostgreSQL exclusivo, TLS, origen único y proveedores externos apagados | Revisar destino, validar configuración y comprobar rechazo de otro host y de compras | Pendiente |
| H02 · REL-02 | Código 04, migración y paquete beta Release | Suites, PostgreSQL, Worker, AOT, firma y huellas. Separar APK de ensayo y distribuible | Pendiente |
| H03 · REL-03 | Publicar la rama aislada y verificar CI | SHA remoto, cuatro etapas Azure y manifiesto de validated-release con la misma revisión | Pendiente |
| H04 · REL-04 | Preparar respaldo, migrar la base de beta y desplegar el SHA aprobado | Salud, versión, autenticación, escritura y lectura en HTTPS desde el APK sin túnel. Registrar retorno | Pendiente |
| H05 · MAP-01 | Crear viaje, denegar ubicación y seleccionar los dos tipos de marcador sobre cartografía real | Android físico, paquete y firma admitidos, ES y EN, 100 % y 150 %, privacidad y panel | Pendiente |
| H06 · MAP-02 | Ciudades, flechas, superposición, cierre y cambio de acceso | FM-01 a FM-04, prueba de 30 minutos, PIN, cinco cambios, doble toque, Atrás y salida sin red | Pendiente |
| H07 · FIN-01/02/03 | Delimitar lo probado, los pendientes externos y la distribución | Contrastar con la matriz 04, separar validación local, remota, física y de tercero. Comprobar limpieza y diff | Pendiente |

## Decisión de aislamiento

La app sigue en desarrollo, sin usuarios reales ni clientes anteriores. El servicio existente `travelcompanion-api` despliega cada commit de `main` según Render, incluso si el YAML del repositorio sugiere otra cosa. La rama `codex/beta-https` evita dispararlo. El servicio y su PostgreSQL 16 `travelcompanion-db-v3` se conservan.

El espacio actual ya tiene [su única instancia de PostgreSQL Free](https://render.com/docs/free). [Otra base lógica](https://render.com/docs/postgresql-creating-connecting#adding-multiple-databases-to-a-single-instance) podría separar tablas y permisos, pero compartiría recursos, disponibilidad y vencimiento el 7 de enero de 2027. Se propone un [espacio Hobby](https://render.com/docs/team-members) vacío, con una instancia Free exclusiva para datos sintéticos. Registrar su propia caducidad al crearla. Preparar la base después de confirmar CI para no consumir su plazo antes de tiempo. No contratar recursos pagos.

## Secuencia de publicación y retorno

1. **Revisión**. Comparar `git rev-parse HEAD` con `git ls-remote --heads origin codex/beta-https`. En [GitHub Actions](../../.github/workflows/ci.yml) exigir éxito de Build, PostgreSQL, Android, iOS y ReleaseCandidate en ese SHA. Descargar `validated-release` de esa ejecución. Comprobar `manifest.json` contra el SHA, el ID de ejecución, intento y `refs/heads/codex/beta-https`, además de `api/TravelCompanion.Api.dll` y `migrations.sql`. Si cambia el SHA, repetir.
2. **Destino**. Seleccionar explícitamente el espacio exclusivo de la beta. Confirmar inventario, región Frankfurt, plan Free y que ningún recurso pertenezca al servicio actual. Registrar versión, configuración sin secretos y estado previo. En el primer alta dejar constancia de que no hay una revisión anterior. Enlazar la rama de beta con sincronización manual. Validar y aplicar primero [render.beta-db.yaml](../../render.beta-db.yaml). Comprobar nombre real `tc_beta_*`, propietario y endpoint de la instancia nueva. Mantener el acceso externo cerrado, excepto la IP puntual del operador durante respaldo y migración.
3. **Datos**. Conectar por TLS usando variables privadas del proceso. Obtener copia `pg_dump -Fc` de la base de beta antes del cambio y comprobar restauración en un destino descartable. Revisar el SQL idempotente. Desde el directorio `api` del artefacto validado, usar `ASPNETCORE_ENVIRONMENT=InternalBeta`, `DATABASE_URL` externa solo de esa base, `BetaTesting__DatabaseName`, `FreePreview__MarkerObfuscationKey` privada y `BetaTesting__ApiOrigin`. Para la primera migración sin servidor HTTP se admite `https://beta.invalid` si Render aún no asignó la URL. Ejecutar `dotnet TravelCompanion.Api.dll --check-launch` sin PIN. Inyectar cuatro PIN distintos de seis dígitos en `BetaTesting__Pins__V7`, `__V14`, `__V21` y `__Control` con el mismo prefijo solo para `dotnet TravelCompanion.Api.dll --migrate`. Conservarlos en custodia privada para reintentos. Validar cuatro accesos y tres ciudades. Retirar variables temporales y cerrar el acceso externo incluso ante error. El arranque ordinario no migra.
4. **API**. Volver a cotejar la punta de la rama. Validar y aplicar [render.beta.yaml](../../render.beta.yaml) en el mismo espacio. El Blueprint toma de Render el origen real y la conexión interna a la base ya migrada. Comprobar auto deploy desactivado, ausencia de Worker y de PIN en el servicio, y SHA del despliegue activo. Verificar HTTPS sin redirección, `GET /health` y `GET /health/ready` con 200 y `database=ok` en la segunda. Confirmar el rechazo de operaciones comerciales, correo, registro de avisos y administración. No usar el destino predeterminado de Publish-Api.
5. **Android**. Con la URL efectiva verificada en Render, generar un APK distinto al de ensayo. Verificar origen único, firma, SHA-256, versión y paquete. Desde una instalación limpia, sin `adb reverse` ni loopback, repetir acceso Free, acceso privado, escritura, reintento y lectura tras reiniciar. Registrar versión, idioma, escala y capturas sin credenciales. Cualquier fallo detiene la distribución.
6. **Retorno**. Suspender solo la beta fallida. Si había una versión anterior verificada, volver a su SHA y configuración compatible. Ante daño de datos, restaurar la copia en un destino aislado, verificarla antes de cambiar la conexión y repetir salud y prueba funcional. Si no existe versión previa, dejar la beta suspendida y preservar la copia. Nunca conmutar a la base original.

## Mapa Free en teléfono físico

Firmas comprobadas localmente con `apksigner verify --print-certs` y paquetes con `aapt dump badging`. La restricción Android de la clave de Maps SDK debe admitir cada pareja que se vaya a probar. Verificar de nuevo el APK definitivo si se vuelve a firmar. No publicar la clave ni quitar sus restricciones.

| Uso | Paquete | SHA-1 del certificado local |
|---|---|---|
| Laboratorio local mediante USB | `com.yuku.travelcompanion.review` | `D8:7F:FF:25:3F:E0:F8:FD:50:F0:FA:82:6F:A0:9A:8F:F2:0D:09:69` |
| Beta contra Render | `com.yuku.travelcompanion.beta` | `D8:7F:FF:25:3F:E0:F8:FD:50:F0:FA:82:6F:A0:9A:8F:F2:0D:09:69` |

- Registrar el dispositivo sin serial ni datos personales, comprobar depuración USB autorizada y pantalla desbloqueada por el titular. Preservar instalaciones previas y configuración de pantalla. No usar biometría ni activar TalkBack. Si una escala requiere un cambio global sin autorización, registrar esa combinación como pendiente.
- Para [FM-01 a FM-04](free-map-pins.md) abrir «Crear viaje», denegar ubicación y esperar cartografía legible. En Tokio hay 2 gratuitos de 66, en Kioto 2 de 65 y en Osaka 0 de 65. Osaka vacía se comprueba por separado en el catálogo local original. Tocar directamente azul con tilde y rojo con candado. Verificar privacidad, prioridad del gratuito si se superponen, resaltado dorado con símbolo y panel que permita ver el marcador. Un fondo vacío o una selección por categoría no acreditan el toque.
- En ES y EN, a 100 % y 150 %, comprobar flechas, cierre, ciudad, regreso, reintento sin red, restauración de color, acción de 30 minutos y acceso con PIN. Probar cinco cambios de titular sintético con doble toque, Atrás y salida sin red. No debe reaparecer información privada. Repetir MAP-01 con la firma y host finales.

## Evidencia del candidato antes del push

| ID | Resultado comprobado | Qué falta |
|---|---|---|
| H01 | Render CLI 2.28.0 validó la base y, en una composición temporal solo para validar, ambos YAML juntos. La API sola informó las dos referencias a la base todavía inexistente. No se aplicó la composición. El ensayo local de InternalBeta pasó. | Crear el espacio, validar los dos pasos en destino y comprobar el proxy, la red y la configuración efectiva. |
| H02 | 1.950 pruebas aprobadas, ninguna fallida y una omitida. Worker y Android Release beta compilaron. | Recompilar con el origen definitivo y verificar en el teléfono. |
| H03 | Se añadió el disparador de rama y el build Android beta sin publicar el APK de ensayo. La validación local de sintaxis y seguridad de Azure pasó. Terraform 1.15.2 local, fmt y validate sin errores. | Reautenticar Azure CLI, identificar la pipeline y cotejar la ejecución y el artefacto con el commit publicado. Docker local no respondió y el agente iOS se comprueba en CI. |
| H04 | Dos ensayos locales de TLS y migración. Recuperación en otra base con relectura y reintento correctos. | No hay un servicio de beta ni respaldo en Render. Faltan publicación, retorno remoto y prueba fuera de ADB. |
| H05, H06 | 29 pruebas de FreeMapStore y FreeMapViewModel aprobadas. Recuentos y privacidad verificados por API. Ambos certificados locales verificados. | Sin teléfono en ADB, sin confirmar las restricciones de Maps y sin evidencia física de marcadores ni de las cuatro combinaciones. No se cambiaron ajustes del usuario ni se ejecutó TalkBack. |
| H07 | Se conserva el dictamen de las 36 filas de la ronda 04. No se habilita distribución. | Repetir en el APK definitivo y el servicio real de beta. Separar la sesión del probador independiente. |

### Ensayo local y comandos

El inventario de 947 entradas de fuentes y archivos de compilación tuvo SHA-256 `0CE7595EF12E2A5F7BC2A267F1745E899DAC8170A3605CE86C019DB5BCFC8034` antes y después, idéntico al de 04. No incluye los YAML ni el registro. Las evidencias de compilación y TRX quedan en `artifacts/beta05/`, fuera del commit. La DLL ensayada es la publicación de 04, SHA-256 `5641A5B73C756811E38607AE20748EF34CBC03B7AEE0596736A7C0A20338BD1C`. No sustituye a la publicación de Azure.

```powershell
# Usar TRAVELCOMPANION_TEST_POSTGRES únicamente con un clúster descartable en loopback.
$out = 'artifacts/beta05'
$cache = @('-p:NuGetAudit=false', "-p:RestoreSources=$HOME/.nuget/packages", '--verbosity', 'minimal')
$flags = @('--artifacts-path', "$out/autoc", '-c', 'Release', '-p:RunAnalyzers=true', '-p:EnableNETAnalyzers=true') + $cache
foreach ($p in 'Api', 'Shared', 'Mobile') {
    dotnet test "tests/TravelCompanion.$p.Tests/TravelCompanion.$p.Tests.csproj" @flags --logger "trx;LogFileName=$p.trx" --results-directory $out
}
dotnet build src/TravelCompanion.Notifications.Worker/TravelCompanion.Notifications.Worker.csproj @flags
# Tras restaurar el destino Android y Shared en la misma ruta de compilación aislada
dotnet build src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj -c Release -f net10.0-android --no-restore --no-incremental --artifacts-path $buildRoot @cache -p:TravelCompanionBeta=true -p:TravelCompanionBetaApiBaseUrl=https://beta.invalid -p:AndroidPackageFormats=apk
terraform -chdir=infra/terraform fmt -check -recursive
terraform -chdir=infra/terraform validate -json
render blueprints validate render.beta-db.yaml -o json
Get-Content render.beta-db.yaml,render.beta.yaml | Set-Content "$out/validation-only.yaml" -Encoding utf8
render blueprints validate "$out/validation-only.yaml" -o json
render blueprints validate render.beta.yaml -o json
```

- API 788 aprobadas, incluidas 67 con PostgreSQL en el nombre, las migraciones, 7/14/21 días y 14 sin Osaka. Una prueba Yuku omitida por ausencia de la exportación privada de noviembre. Shared 122, Mobile 1.040. Worker sin advertencias. Se usó caché NuGet local sin consulta de vulnerabilidades.
- Android 1.0 (155), arm64-v8a y x86_64, trimming y AOT. Compilación con 210 advertencias y cero errores. SHA-256 de `preflight.invalid.apk` **solo para compilación** `994156D35A67DA70DAB1F8EDB478FA9D1838A858F8CA94CB89EE204FFDB7E38A`. No instalar ni distribuir. El único paquete para el laboratorio local es el de revisión de 04.
- PostgreSQL 17.10 temporal con TLS, Kestrel HTTPS en loopback y certificado efímero. `--check-launch` confirmó proveedores desactivados. Dos ejecuciones de `--migrate` conservaron cuatro accesos y tres ciudades. Sin PIN en el arranque, ambos controles de salud dieron 200 y disponibilidad informó `database=ok`. Otro host, compras, callbacks, correo, dispositivos y administración dieron 404. El mapa devolvió los recuentos indicados arriba y ocultó los datos restringidos. Los cuatro accesos dieron titulares distintos.
- En V7, configuración en revisión 1 y alta de actividad en revisión 2. Tras nueva sesión y reintento con la misma clave se conservó una única fila, mismo ID y revisión. Una copia posterior con `pg_dump -Fc --no-owner --no-acl` se restauró con `pg_restore --exit-on-error --no-owner --no-acl` en otra base. Salud, autenticación, escritura repetida y agenda conservaron el resultado. No se usaron datos del servicio existente.
- Los dos laboratorios quedaron detenidos. El ensayo TLS retiró certificados, datos y copia. En el clúster aparte de regresión se retiró la contraseña temporal y se comprobó el cierre del puerto. La revisión automática bloqueó por política el borrado de las carpetas temporales `%TEMP%\tc5-regression-fdc05cfd462046c885d98812a188403f` (unos 198 MiB de datos sintéticos) y `%TEMP%\tc5-regression-bc21682d39b042e29d06816b9296e647` (vacía). Están fuera del repositorio.

### Pendientes de la matriz 04

Para FIN-01 repetir V7, V14 y V21 desde instalaciones limpias del APK final. Incluir dos titulares y permisos revocados o vencidos (ENT-02 e INT-05), pérdida del acuse y reintento (INT-01), traslado y aviso sin entrega (TRA-03), teclados, Documentos y blancos de 48 dp (UX-02), y memoria tras ciclos prolongados (MED-02). Para FIN-02 hace falta una persona ajena al desarrollo que intente V7 sin guía de navegación. Registrar ayudas y abandonos. BUS-01/02 usan dobles para respuestas externas. BUS-04 permanece fuera de la beta, con alta manual disponible. VIA-05 mide escenarios sintéticos, sin certificar desplazamientos reales.
