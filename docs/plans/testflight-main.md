# TestFlight con la API principal

24 de diciembre de 2026. Candidato **1.0 (69)** desde `codex/yuku-japan-revamp`, con las correcciones móviles de Android 191 a 193. El perfil `TESTFLIGHT_MAIN` usa la API principal de Render. Puede compilarse desde esta rama sin integrar los cambios en `main`. El número 69 sigue sujeto a confirmación en App Store Connect.

| ID | Criterio y flujo | Verificación | Implementación | Local | Mac y dispositivo |
|---|---|---|---|---|---|
| TF-01 | Activar solo iOS Release con número de compilación local o propiedad de MSBuild. | Probar precedencia, espacios, archivo inválido y número inválido. | Hecha | Pasa | Confirmar número en archivo |
| TF-02 | Mantener el identificador de la app, la firma y la URL HTTPS principal. Evitar redirecciones y cambios de origen. | Evaluar el proyecto, rechazar combinaciones incompatibles y revisar la resolución de la URL. | Hecha | Pasa en configuración | Firma y tráfico pendientes |
| TF-03 | Desactivar compras, avisos y geocodificación de direcciones en la prueba. Excluir StoreKitBridge. | Revisar servicios y elementos incluidos, compilar el cliente y comprobar el archivo firmado. | Hecha | Pasa en DLL administrada | Pendiente |
| TF-04 | Conservar iOS normal, Android beta y los demás perfiles. | Comparar el proyecto sin activación, en Debug y para Android. | Hecha | Pasa en MSBuild | Sin archivo nativo |
| TF-05 | Archivar en Visual Studio con Pair to Mac y probar en TestFlight. | Comprobar número, firma, arranque, Free y acceso por PIN desde iPhone. | Procedimiento listo | Sin firma | Titular |

## Publicación manual

1. Verificar en App Store Connect que el número sea superior al último usado para la versión 1.0 de `com.yuku.travelcompanion.app`. Usar una única vía por número de compilación.
2. Esta PC ya tiene `69` en `src/TravelCompanion.Mobile/TestFlight.build.user`. Guardar solo el entero positivo si hay que cambiarlo y recargar el proyecto en Visual Studio. El archivo está ignorado por Git. En otra máquina se puede usar `-p:TravelCompanionTestFlightBuild=69`, que tiene prioridad. Evitar las propiedades de beta Android y revisión local.
3. Conectar Pair to Mac, seleccionar Mobile, Release, dispositivo iOS ARM64 y recompilar. Confirmar que el certificado de distribución y el perfil manual están disponibles en el Mac. Archivar y verificar el identificador, la firma y el número. Este perfil excluye el puente nativo y no requiere su ZIP.
4. Distribuir el archivo firmado en App Store Connect. Para un compañero ajeno al equipo de App Store Connect, elegir un grupo de [pruebas externas](https://developer.apple.com/help/app-store-connect/test-a-beta-version/invite-external-testers/) y prever revisión de Apple. Evitar la opción de uso exclusivamente interno si se necesita esa invitación. Tras el procesamiento y la aprobación que corresponda, instalar en un iPhone de prueba. Verificar que abre el mapa Free y que una identidad de prueba del entorno principal puede acceder por PIN, guardar y reabrir el viaje. Comprobar que no aparecen compras ni avisos reales.

Esta compilación habla con `https://travelcompanion-api-57dw.onrender.com`. Los viajes, los PIN y el catálogo de la beta aislada corresponden a otra base. Usar datos sintéticos autorizados para el servicio principal. La desactivación de compras y avisos locales solo afecta al cliente.

**Salida del perfil.** Mientras exista el archivo local, cada Release de iOS en esta copia se prepara para la prueba. Para recuperar la compilación habitual, retirar el archivo, omitir la propiedad, recargar, limpiar y recompilar con [el puente de StoreKit](../ios-storekit-build.md). Verificar el número antes de cada carga. No enviar la variante de pruebas a revisión comercial.

## Automatización opcional

**Archivo en el Mac.** Con la rama actualizada en el Mac, .NET 10 con MAUI iOS, Xcode compatible y la identidad de distribución y el perfil del proyecto instalados, ejecutar `bash scripts/archive-testflight.sh 69` desde la raíz. [El script](../../scripts/archive-testflight.sh) genera y comprueba la firma, el identificador, la versión, el destino de dispositivo y el perfil de distribución. Deja `artifacts/testflight/69/YUKU-1.0-69.ipa` para cargar con Transporter. Rechaza sobrescribir una IPA ya existente. Esta vía conserva las credenciales en el Mac.

**GitHub Actions.** [TravelCompanion CI](../../.github/workflows/ci.yml) admite la carga opcional después de Build, PostgreSQL, Android, iOS y ReleaseCandidate. El push de la rama del revamp no lanza el flujo. Una ejecución normal o un PR dejan la carga desactivada. El job de firma requiere una ejecución manual desde `codex/yuku-japan-revamp`, número explícito y `upload_testflight=true`. Para habilitarlo por primera vez, el titular debe preparar el entorno [testflight en GitHub](https://github.com/JuanBZ92/TravelCompanion/settings/environments). Restringirlo a esa rama y exigir revisión antes de entregar las credenciales al ejecutor. Guardar únicamente allí los siguientes secretos. Nunca pegarlos en el chat ni subirlos al repositorio.

| Secretos de entorno | Contenido |
|---|---|
| `IOS_P12_BASE64`, `IOS_P12_PASSWORD` | Identidad Apple Distribution del proyecto con su clave privada exportada en un .p12 protegido, codificado en base64, y contraseña de exportación. |
| `IOS_PROFILE_BASE64` | Perfil App Store Connect para el identificador y certificado correctos, archivo .mobileprovision en base64. |
| `ASC_KEY_ID`, `ASC_ISSUER_ID`, `ASC_KEY_BASE64` | ID de clave de equipo de App Store Connect con permiso de carga, ID del emisor y contenido del .p8 en base64. |

En macOS se puede usar `base64 -i archivo | pbcopy` para cada archivo y pegar directamente en el secreto correspondiente. Cuidar también el portapapeles. El ejecutor macOS temporal importa la identidad, verifica la IPA y pide validación a Apple antes de subirla. La limpieza se ejecuta también ante un error. No se publica una IPA como artefacto de GitHub.

Para comprobar la rama sin enviar nada, ejecutar el flujo en Actions con la carga desmarcada. Si el formulario muestra los campos de la rama predeterminada, se puede seleccionar el flujo de esta rama con GitHub CLI autenticada. El **segundo** comando solicita la carga real. Ejecutarlo únicamente después de revisar el commit y confirmar en Apple el número disponible.

```sh
gh workflow run ci.yml --ref codex/yuku-japan-revamp -f testflight_build=69 -f upload_testflight=false
gh workflow run ci.yml --ref codex/yuku-japan-revamp -f testflight_build=69 -f upload_testflight=true
```

Tras una carga, revisar el procesamiento en App Store Connect, las preguntas de exportación y los grupos de TestFlight. El flujo no cambia grupos ni envía a revisión comercial. Ante una interrupción, comprobar si Apple recibió la compilación antes de repetir. Probar en iPhone las franjas sin paradas, el regreso desde la ficha al listado y luego al itinerario, la selección de pestañas y el filtro Comer con más de tres recomendaciones permitidas.

Referencias de [firma en GitHub](https://docs.github.com/en/actions/how-tos/deploy/deploy-to-third-party-platforms/sign-xcode-applications), [ejecución manual](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/manually-run-a-workflow), [publicación de MAUI](https://learn.microsoft.com/en-us/dotnet/maui/ios/deployment/publish-cli?view=net-maui-10.0) y [carga en Apple](https://developer.apple.com/help/app-store-connect/manage-builds/upload-builds/). Se reutilizan las acciones oficiales fijadas por SHA de [checkout v7.0.1](https://github.com/actions/checkout/releases/tag/v7.0.1), [setup-dotnet v6.1.0](https://github.com/actions/setup-dotnet/releases/tag/v6.1.0) y [upload-artifact v7.0.2](https://github.com/actions/upload-artifact/releases/tag/v7.0.2) para los artefactos de CI.

## Comprobación local

En el candidato 69 pasó la evaluación de MSBuild. Pasaron 1579 de 1579 pruebas móviles, incluidas las 197 del filtro de navegación y recomendaciones. La compilación administrada para dispositivo dejó la DLL de SHA-256 `3A9D712D83FFE50237A386BC9C872EF0B76B64CAD062C6C16A7106C412F9408F`. Resultados y registros locales en `G:/YukuRevamp/TF69`. Se verificaron la estructura del YAML y la sintaxis de Bash. Se simularon ocho combinaciones de entrada y rama, seis casos de archivo y tres respuestas de validación y carga. Falta probar la firma y la comunicación con Apple con las credenciales del titular.

En Windows, SDK 10.0.401, con la caché local de paquetes. [Prueba del perfil](../../scripts/Test-TestFlightProfile.ps1) mediante evaluación de MSBuild. La primera restauración propagó el destino iOS a Shared y produjo NU1101 al buscar paquetes de iOS 26.0. La restauración separada mantuvo Shared en su propio destino. Comandos desde la raíz en PowerShell:

```powershell
./scripts/Test-TestFlightProfile.ps1
$out = Join-Path $PWD 'artifacts/release-main-20261219/ios'
$mobile = 'src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj'
$flags = @('--artifacts-path', $out, '-p:Configuration=Release', '-p:NuGetAudit=false',
    "-p:RestoreSources=$HOME/.nuget/packages", '--disable-build-servers', '--verbosity', 'minimal')
dotnet restore $mobile --no-dependencies -p:TargetFramework=net10.0-ios -r ios-arm64 @flags
dotnet restore src/TravelCompanion.Shared/TravelCompanion.Shared.csproj @flags
dotnet build $mobile -c Release -f net10.0-ios --no-restore -t:Compile -p:RuntimeIdentifier=ios-arm64 @flags
```

La compilación administrada terminó con cero errores y cero advertencias. Se comprobaron los metadatos de la URL de Render y los tipos de la DLL. Están presentes `InternalTestStore` y `UnsupportedReservationNotifications`. Quedaron fuera `NativeStorePurchaseService` y `ReservationNotifications`. Faltan enlace nativo, firma, archivo, carga y prueba en un iPhone.
