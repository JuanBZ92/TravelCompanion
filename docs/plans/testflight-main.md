# TestFlight interno desde main

19 de diciembre de 2026. Perfil de pruebas de iOS Release sobre la API principal de Render. La publicación y la distribución quedan a cargo del titular.

| ID | Criterio y flujo | Verificación | Implementación | Local | Mac y dispositivo |
|---|---|---|---|---|---|
| TF-01 | Activar solo iOS Release con número de compilación local o propiedad de MSBuild. | Probar precedencia, espacios, archivo inválido y número inválido. | Hecha | Pasa | Confirmar número en archivo |
| TF-02 | Mantener el identificador de la app, la firma y la URL HTTPS principal. Evitar redirecciones y cambios de origen. | Evaluar el proyecto, rechazar combinaciones incompatibles y revisar la resolución de la URL. | Hecha | Pasa en configuración | Firma y tráfico pendientes |
| TF-03 | Desactivar compras, avisos y geocodificación de direcciones en la prueba. Excluir StoreKitBridge. | Revisar servicios y elementos incluidos, compilar el cliente y comprobar el archivo firmado. | Hecha | Pasa en DLL administrada | Pendiente |
| TF-04 | Conservar iOS normal, Android beta y los demás perfiles. | Comparar el proyecto sin activación, en Debug y para Android. | Hecha | Pasa en MSBuild | Sin archivo nativo |
| TF-05 | Archivar en Visual Studio con Pair to Mac y probar en TestFlight. | Comprobar número, firma, arranque, Free y acceso por PIN desde iPhone. | Procedimiento listo | Sin firma | Titular |

## Publicación manual

1. Verificar en App Store Connect que el siguiente número esté libre para la versión 1.0 de `com.yuku.travelcompanion.app`. En esta PC se preparó **68** como candidato. No se consultó Apple. Ajustar si corresponde.
2. Guardar solo ese entero positivo en `src/TravelCompanion.Mobile/TestFlight.build.user` y recargar el proyecto en Visual Studio. El archivo está ignorado por Git. En otra máquina se puede usar `-p:TravelCompanionTestFlightBuild=68`, que tiene prioridad. No usar las propiedades de beta Android ni de revisión local.
3. Conectar Pair to Mac, seleccionar Mobile, Release, dispositivo iOS ARM64 y recompilar. Confirmar que el certificado de distribución y el perfil manual están disponibles en el Mac. Archivar y verificar el identificador, la firma y el número. Este perfil excluye el puente nativo y no requiere su ZIP.
4. Distribuir el archivo firmado en App Store Connect. Para un compañero ajeno al equipo de App Store Connect, elegir un grupo de [pruebas externas](https://developer.apple.com/help/app-store-connect/test-a-beta-version/invite-external-testers/) y prever revisión de Apple. Evitar la opción de uso exclusivamente interno si se necesita esa invitación. Tras el procesamiento y la aprobación que corresponda, instalar en un iPhone de prueba. Verificar que abre el mapa Free y que una identidad de prueba del entorno principal puede acceder por PIN, guardar y reabrir el viaje. Comprobar que no aparecen compras ni avisos reales.

Esta compilación habla con `https://travelcompanion-api-57dw.onrender.com`. Los viajes, los PIN y el catálogo de la beta aislada corresponden a otra base. Usar datos sintéticos autorizados para el servicio principal. La desactivación de compras y avisos locales solo afecta al cliente.

**Salida del perfil.** Mientras exista el archivo local, cada Release de iOS en esta copia se prepara para la prueba. Para recuperar la compilación habitual, retirar el archivo, omitir la propiedad, recargar, limpiar y recompilar con [el puente de StoreKit](../ios-storekit-build.md). Verificar el número antes de cada carga. No enviar la variante de pruebas a revisión comercial.

## Comprobación local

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
