# Implementación del viaje pago

Base y criterios en [el plan](PLAN_MEJORAS_03.md). Las 68 pruebas de la ronda previa solo sirven de referencia.

## Cambios realizados

1. **Salida y aislamiento.** AppShell oculta el grupo autenticado al salir y controla la visibilidad de las secciones sin quitar su único contenido durante la transición nativa. Ignora eventos diferidos de otra sesión o emitidos durante la salida. El historial y la guarda de navegación impiden volver al área privada tras cerrar sesión. El encabezado del mapa conserva la salida aun si falla la carga de ciudades. Se revalida el permiso de edición al iniciar y enviar una operación, también al confirmar un solapamiento. Las pruebas reprodujeron el intento de editar con permiso vencido y el envío posterior a la revocación. Ver [antes](artifacts/impl09/time/evidence/access-red.trx) y [después](artifacts/impl09/time/evidence/access-green.trx).
2. **Horarios.** El editor usa la hora local del viaje y preserva la zona explícita del evento. Al reabrir no convierte la fecha al teléfono. Limpia la zona anterior si falla la carga de otro viaje. Valida zonas desconocidas, horas inexistentes y ambiguas, y muestra zona y avisos. Los instantes de aviso se presentan en el huso del teléfono. Sin migraciones. Se verifican cálculos y API de recordatorios, sin emitir notificaciones reales.
3. **Búsqueda manual.** Catálogo, hotel y lugar comparten la clasificación de sugerencias en Shared. El servidor aplica permisos y revisa todas las ciudades antes de llamar a Google Places. El contrato de autocompletado conserva `City`, admite `Cities` opcional y devuelve la ciudad de cada sugerencia. Se admiten hasta ocho ciudades distintas por consulta. Con más, el editor conserva la carga manual sin enviar un ámbito incompleto. Si falta contenido, como máximo se consulta el origen y el destino, o una ciudad para hotel. Se conserva el identificador de YUKU o Google al guardar. Las respuestas antiguas se descartan.
4. **Planificación.** La generación, el reemplazo y la aplicación usan el catálogo del viaje elegido. Se evita que una prueba Free distinta restrinja un viaje pago. Se filtran hoteles ya usados, otras ciudades y solapamientos con reservas exactas. Se comprueban de nuevo permisos, revisión y selección al aplicar. La pantalla permite descartar y distingue los momentos sin ideas. En la compilación interna, una lectura de opciones para ese viaje permite trabajar con loopback sin salida pública. El perfil normal conserva su comprobación de conectividad.
5. **Configuración.** Las pruebas HTTP amplían el recorrido del PIN pago con los dos extremos válidos de duración, agregar y quitar una tercera ciudad, cambiar y quitar hoteles, rechazar una edición desactualizada y conservar los datos válidos. Se mantienen los contratos de revisión e idempotencia.
6. **Sin conexión.** Se usa la preparación y el reintento existentes. Las pruebas cubren cancelación, catálogo pendiente, recuperación, pérdida de respuesta, separación de titular y viaje y rechazo de una revisión antigua.
7. **Interfaz.** Ajuste de líneas en las acciones de mapa, bases, editor y planificador. Controles de formulario de al menos 48 dp. El mapa reserva espacio para la ficha seleccionada. Los contadores permiten abrir la misma selección libre o restringida sin depender del toque preciso en un pin. Se mantiene la ocultación de datos restringidos. Se localizaron títulos, franjas, acciones, validaciones y estados del editor en ES y EN.

## Pruebas sobre el candidato interno

Compilación Release con .NET 10, paquetes locales, analizadores habilitados y sin consultar índices de NuGet. El [manifiesto completo](artifacts/impl09/all-release.sha256) incluye las entradas de src, tests, props y targets, también las fuentes sin seguimiento. Base Git `a78ef115b7c215907250531ac31bdc820f030d69`. La prueba nativa usa la API local publicada en un directorio de artefactos, con perfil interno y PostgreSQL 17 temporal. Se comprobó el cierre de compras, correo, OpenAI, Google Places y Routes con `--check-launch`.

| Comprobación | Resultado |
|---|---|
| [API y analizadores](artifacts/impl09/TravelCompanion.Api.log), [Worker](artifacts/impl09/TravelCompanion.Notifications.Worker.log) | Compilados, cero errores y cero advertencias. |
| [API y PostgreSQL](artifacts/impl09/Api.trx) | 759 aprobadas, cero fallos y una omitida. 62 casos con Postgres en su nombre, incluidos reintentos, concurrencia y reversión. |
| [Mobile](artifacts/impl09/Mobile.trx) | 1.015 aprobadas, sin fallos ni omisiones. Se enlazan ViewModels y servicios reales con dependencias de prueba. |
| [Shared](artifacts/impl09/Shared.trx) | 110 aprobadas, sin fallos ni omisiones. |
| [Android](artifacts/impl09/android.log) | APK interno Release con AOT y trimming, cero errores y 206 avisos XC0025. El repositorio desactiva expresamente la compilación de bindings con Source. |

La única omisión es `Local_November_export_preserves_all_visits_and_updates_one_dinner_in_memory`. Requiere un archivo privado en `YUKU_NOVEMBER_JSON`, ajeno a los casos sintéticos. Los filtros de desarrollo no se suman al total. Una primera ejecución de API heredó un valor vacío para `InternalTesting:Enabled`. Las 176 excepciones de conversión se resolvieron quitando esa variable del proceso de pruebas junto con las demás opciones del lanzador. Se repitió la suite completa en otra base local. El primer intento Android con un único RuntimeIdentifier no restauró Shared. Se usaron los destinos predeterminados del proyecto.

### Comandos equivalentes de la verificación final

Ejecutar desde la raíz con PowerShell 7. Para la prueba PostgreSQL se generó un clúster SCRAM nuevo limitado a 127.0.0.1. Se verificó `data_directory` antes de crear `tc9_checks` en él y se pasó su conexión exclusivamente al proceso de pruebas. Nunca usar una conexión remota. La variable de conexión temporal no se guarda en el informe.

```powershell
$out = Join-Path $PWD 'artifacts/impl09'
$local = @('-p:NuGetAudit=false', "-p:RestoreSources=$HOME/.nuget/packages", '--verbosity', 'minimal')
$flags = @('--artifacts-path', "$out/autoc", '-c', 'Release', '-p:RunAnalyzers=true', '-p:EnableNETAnalyzers=true') + $local
foreach ($p in 'TravelCompanion.Api','TravelCompanion.Notifications.Worker') {
    dotnet build "src/$p/$p.csproj" @flags
}
dotnet publish src/TravelCompanion.Api/TravelCompanion.Api.csproj @flags --no-build --no-restore -o "$out/api"
foreach ($p in 'Api','Mobile','Shared') {
    dotnet test "tests/TravelCompanion.$p.Tests/TravelCompanion.$p.Tests.csproj" @flags --logger "trx;LogFileName=$p.trx" --results-directory $out
}
$android = Join-Path $env:TEMP 'tc09-1d3f/android'
$platform = $local + @('--artifacts-path', $android, '-p:TravelCompanionInternalTesting=true', '-p:AndroidPackageFormats=apk')
$m = 'src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj'
dotnet restore $m -p:TargetFramework=net10.0-android @platform
dotnet restore src/TravelCompanion.Shared/TravelCompanion.Shared.csproj @platform
dotnet build $m -c Release -f net10.0-android --no-restore -p:RunAnalyzers=true -p:EnableNETAnalyzers=true @platform
```

La variante interna `InternalTesting__PlannerCatalog=true` agrega 60 opciones de Tokio y 60 de Kioto a las tres originales. Se usa solo con `InternalTesting__Enabled=true`. Los escenarios de proveedor externo emplean dobles. No se conectó ninguna tienda ni se activó la facturación.

## Evidencia del dispositivo

AVD temporal Pixel 6, Android 16 API 36 x86_64, 1080 × 2400 a 420 dpi, zona Europe/Paris. Instalación limpia con `adb -s emulator-5582 install --no-incremental -t`, paquete `com.yuku.travelcompanion.review` versión 1.0 (155). Acceso con PIN asignado y PostgreSQL local por `adb reverse tcp:5289 tcp:5289`. Idioma aplicado solo al paquete de revisión. Pruebas a 1,0 y 1,5 exclusivamente en el emulador descartable. Sin cuentas personales ni TalkBack.

### Primera ronda y defectos descubiertos

APK `63F7D7DD642B14186B00F016DEA46420BC1E7FFA9608069718243F686A17327B` y la misma API del candidato final. Esta ronda queda como registro del diagnóstico.

- [Dos respuestas sin ciudades](artifacts/impl09/native/04-again.png) y [recuperación](artifacts/impl09/native/05-recovered.png) por el botón real. Se pudo [usar la acción completa al 150 %](artifacts/impl09/native/68-es150-map.png) y abrir [la ficha restringida](artifacts/impl09/native/69-es150-pin.png) sin acceder a su nombre.
- La primera desconexión mediante `adb reverse --remove` conservó una conexión HTTP activa. El POST llegó, por lo que se descartó ese intento como prueba sin red. Después de reconectar el transporte ADB sin el túnel se vio el [error del editor](artifacts/impl09/native/33-failure.png), la [revisión 2 intacta](artifacts/impl09/native/33-unsaved.json) y el [cambio único](artifacts/impl09/native/34-retry.json) en la revisión 3 al reintentar.
- [Plan de siete días](artifacts/impl09/native/41-proposal.png) con 27 ideas. [Reemplazo](artifacts/impl09/native/42-replaced.png) y descarte sin cambiar los datos. [Antes](artifacts/impl09/native/38-before-plan.json) y [después](artifacts/impl09/native/44-after-discard.json) tienen la misma huella. La [mañana del traslado](artifacts/impl09/native/47-transfer-plan.png) quedó sin propuestas. La prueba automatizada con dos horarios bloqueados produce 26 ideas. La visita de Android era flexible. La [aplicación con doble toque](artifacts/impl09/native/53-applied.json) añadió solo el restaurante marcado y conservó el tren y la visita.
- Tras [descargar](artifacts/impl09/native/55-downloaded.png), el teléfono mostró [Tokio](artifacts/impl09/native/56-offline-tokyo.png) y [Kioto](artifacts/impl09/native/57-offline-kyoto.png) sin solicitudes nuevas. El [planificador mostró reintento](artifacts/impl09/native/62-retry-plan.png) y volvió a obtener opciones al reconectar.
- La segunda instalación en inglés recuperó las dos bases y el tren. Al [corregir el nombre manual del hotel](artifacts/impl09/native/88-keyboard.png), se perdió la dirección en la [lectura posterior](artifacts/impl09/native/89-setup.json). El [test de reproducción](artifacts/impl09/hotel-before.trx) falló. Se separó la dirección escrita a mano de la ubicación asociada al proveedor. Cambiar de ciudad o sustituir un hotel vinculado sigue limpiando sus referencias. También se corrigieron los singulares observados en [Mapa](artifacts/impl09/native/35-demo.png) y [la selección del plan](artifacts/impl09/native/52-one.png). Se repitieron las pruebas afectadas y se recompiló Android.

### Identidad del candidato final

| Entrada o salida | SHA-256 |
|---|---|
| [Fuentes API y Shared](artifacts/impl09/api-before.sha256) | `739006333E3B25A74B8AF1557F6A529B34A4B5A04123FD6F5801ADCBA7EB5199` |
| [Fuentes Mobile y Shared](artifacts/impl09/mobile-release.sha256) | `B97442ACFDFC289EFE7E2B6AFAE91E252DD66FD14F40AFCADDD51522C0D3B485` |
| [Fuentes y pruebas](artifacts/impl09/all-release.sha256) | `AFF60A72C6B5C7D76D9C546A8B93E3C42174C64260B754A984C44B82DEA21E9A` |
| [API local](artifacts/impl09/api/TravelCompanion.Api.dll) | `898513D837563DA16264E3899B27B8DEBA367D5EED693A2A98E3476D471FD766` |
| [APK interno](artifacts/impl09/review.apk) | `9A80E79799123DCEA288A1DD2CD2FFB6DA4E6CF357D30C0A1616A56F8213C592` |

### Ronda definitiva del 17 de diciembre

Se repitió el recorrido con el APK definitivo de la tabla, una base nueva y un PIN sintético. Se separó el login del emulador de las lecturas de control de `/api/mobile/builder/setup` y `/api/me/schedule`. Cada control abrió y cerró su propia sesión. Los JSON comparan la revisión, el viaje de ambas respuestas, los tramos, hoteles y campos relevantes de la agenda. El [extracto HTTP](artifacts/impl09/native-final/http.txt) contiene rutas seleccionadas sin cuerpos, consultas ni credenciales. Incluye los accesos de control.

| Acción en Android | Resultado contrastado |
|---|---|
| [Instalación limpia](artifacts/impl09/native-final/00-login.png), crear viaje, cancelar bases, cambiar PIN con doble toque, entrar y repetir | [Cinco ciclos](artifacts/impl09/native-final/cycles.txt) en el proceso 12446. Atrás se mantuvo fuera de la zona privada. En el tercer cambio, sin túnel, el servidor siguió en 27 solicitudes. Se reconectó para ingresar. [Cero coincidencias en el búfer de fallos](artifacts/impl09/native-final/crash.txt). |
| [Configurar](artifacts/impl09/native-final/09-bases.png) y [volver a leer](artifacts/impl09/native-final/10-setup.json) | Revisión 1. Tokyo del 10 al 13 de mayo de 2027 con Sakura QA. Kyoto del 13 al 16 con Kamo QA. El [día compartido](artifacts/impl09/native-final/12-transfer.png) muestra la base de llegada. |
| [Buscar Tokyo](artifacts/impl09/native-final/14-catalog.png) en el día del traslado | Cuatro coincidencias locales. [60 solicitudes antes y después](artifacts/impl09/native-final/14-count.txt). Los autocompletados de otras búsquedas manuales sí aparecen en el extracto. La prueba de cero llamadas a Google se hace con un contador en la API. |
| [Activar la vista previa](artifacts/impl09/native-final/16-train.png) y desactivar los avisos antes de guardar | 09:00 en Asia/Tokyo. La vista previa en Europe/Paris indica 23:00 del 12 y 01:15 del 13. [La versión inglesa](artifacts/impl09/native-final/71-en100-reminders.png) muestra los mismos instantes. |
| Cortar el túnel y reconectar ADB sin el reenvío. Intentar guardar. Restablecer el túnel y pulsar dos veces | [Error visible](artifacts/impl09/native-final/17-offline-save.png) sin perder el formulario. [Revisión 1 sin altas](artifacts/impl09/native-final/17-offline.json). Tras el reintento, [revisión 2](artifacts/impl09/native-final/18-saved.json) con un solo tren del 13 de 09:00 a 11:15, 135 minutos y zona de Tokio. Este corte fue anterior a la recepción. El caso de pérdida posterior al commit de la base se probó con PostgreSQL. |
| Buscar [Demo B](artifacts/impl09/native-final/19-demo.png), añadirla y generar [siete días](artifacts/impl09/native-final/25-proposal.png) | Revisión 3 con visita YUKU flexible y tren fijo. 27 ideas y [la mañana del traslado libre de sugerencias](artifacts/impl09/native-final/34-day4.png). El [reemplazo](artifacts/impl09/native-final/26-replace.png) cambió Tokyo QA 59 por Tokyo QA 51. Tras descartar, los ficheros [anterior](artifacts/impl09/native-final/22-before-plan.json) y [posterior](artifacts/impl09/native-final/28-after-discard.json) tienen SHA-256 idéntico. |
| Generar de nuevo, elegir [solo Tokyo QA 60](artifacts/impl09/native-final/36-one.png) y aplicar con doble toque | Un POST a `/api/ai/day-plans/apply` con 200. [Revisión 4](artifacts/impl09/native-final/37-applied.json) con el restaurante YUKU, la visita y el tren. Sin duplicados. |
| [Descargar](artifacts/impl09/native-final/38-downloaded.png), retirar el túnel, reconectar ADB, pasar a segundo plano y reanudar | Se pudo consultar [Sakura QA y la visita](artifacts/impl09/native-final/39-offline-tokyo.png) y [Kamo QA y el tren](artifacts/impl09/native-final/40-offline-kyoto.png). [95 solicitudes antes y después](artifacts/impl09/native-final/40-count.txt). |
| Desinstalar, instalar el mismo APK en inglés, negar ubicación y volver a entrar por PIN | Se recuperaron [los horarios](artifacts/impl09/native-final/55-en150-train.png) y las [bases](artifacts/impl09/native-final/58-en150-bases.png). Tras [editar con teclado](artifacts/impl09/native-final/59-keyboard.png), la [revisión 5](artifacts/impl09/native-final/60-updated.json) contiene Sakura QA II con Base A Tokyo intacta, Kamo QA y tres planes. Volver a guardar el tren dio la [revisión 6](artifacts/impl09/native-final/72-edited.json) con la misma hora, duración y zona. |
| Abrir el mapa sin ciudades en otra instalación limpia y reintentar dos veces | [Primer vacío](artifacts/impl09/native-final/74-empty.png), [segundo vacío](artifacts/impl09/native-final/75-again.png) y [recuperación](artifacts/impl09/native-final/76-retry.png) al restituir las tres ciudades sintéticas. La acción de cambiar PIN siguió visible. |

El veredicto, los límites del mapa y las capturas por idioma y escala están en [VERIFICACION_03.md](VERIFICACION_03.md). Los datos para ejecutar la suite con PostgreSQL se pasaron en `TRAVELCOMPANION_TEST_POSTGRES` solo en el proceso local. El host de Android usó el perfil interno y un clúster independiente. Los archivos bajo `artifacts/impl09` son evidencia local ignorada por Git. El [manifiesto de evidencia](artifacts/impl09/evidencia.sha256) permite comprobar los archivos citados.

### Cierre del entorno

Se verificaron de nuevo los manifiestos de [929 entradas](artifacts/impl09/all-end.sha256), [379 entradas móviles](artifacts/impl09/mob-end.sha256) y [378 entradas del servidor](artifacts/impl09/api-end.sha256), el APK y la DLL. Coinciden con la tabla. Eliminar el paquete de revisión y restituir los ajustes del AVD dejó el [estado final](artifacts/impl09/native-final/restored.txt) igual al [inicial](artifacts/impl09/native-final/before.txt). Se retiró el túnel, se detuvieron el host y PostgreSQL, se comprobó que el puerto local 5289 quedó libre y se eliminaron el AVD temporal y el archivo protegido del PIN. El teléfono personal quedó fuera de las pruebas.

Quedan archivos temporales de compilación y PostgreSQL fuera del repositorio. La revisión automática bloqueó el borrado recursivo de dos directorios temporales de PostgreSQL por política, sin más detalle. El intento inicial de usar `D:\tc09-1d3f\avd` encontró acceso denegado y no se pudo retirar ese directorio. El emulador usado se creó en el directorio temporal de C. Sin cambios en el índice, commits, push ni despliegue.
