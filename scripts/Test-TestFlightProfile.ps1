# Evaluates the real project without restoring packages, signing, or touching the user's build file.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false # Negative cases assert the exit code and diagnostic below.
$project = Join-Path $PSScriptRoot '../src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj'
$fixture = Join-Path ([IO.Path]::GetTempPath()) ("TestFlight-{0}.user" -f [Guid]::NewGuid())
$origin = 'https://travelcompanion-api-57dw.onrender.com'

function Read-TestFlightProfile([string[]]$Overrides = @(), [string]$ExpectedError = '') {
    $argsForBuild = @(
        'msbuild', $project, '-nologo', '-verbosity:minimal',
        '-target:ValidateTestFlightProfile,ValidateBetaProfile',
        "-p:_TestFlightFile=$fixture", '-p:StoreKitBridgeFramework=probe.xcframework',
        '-getProperty:ApplicationVersion,ApplicationId,DefineConstants,TravelCompanionApiBaseUrl,ProvisioningType',
        '-getItem:Compile,NativeReference,XcodeProject'
    )
    if (!($Overrides -match '^-p:TargetFramework=')) { $argsForBuild += '-p:TargetFramework=net10.0-ios' }
    if (!($Overrides -match '^-p:Configuration=')) { $argsForBuild += '-p:Configuration=Release' }
    $output = & dotnet @argsForBuild @Overrides 2>&1
    $status = $LASTEXITCODE
    $text = $output -join [Environment]::NewLine
    if ($ExpectedError) {
        if ($status -eq 0 -or !$text.Contains($ExpectedError)) { throw "Expected rejection matching '$ExpectedError'." }
        return
    }
    if ($status -ne 0) { throw "MSBuild profile evaluation failed ($status)." }
    return ($text | ConvertFrom-Json)
}

function Assert-TestFlightProfile($Profile, [string]$Build) {
    $p = $Profile.Properties
    if ($p.ApplicationVersion -cne $Build -or $p.ApplicationId -cne 'com.yuku.travelcompanion.app' -or
        $p.ProvisioningType -ne 'manual' -or $p.TravelCompanionApiBaseUrl -cne $origin -or
        $p.DefineConstants -notmatch '\bTESTFLIGHT_MAIN\b' -or $p.DefineConstants -match 'INTERNAL_BETA|INTERNAL_TESTING' -or
        $Profile.Items.NativeReference.Count -or $Profile.Items.XcodeProject.Count -or
        $Profile.Items.Compile.Identity -match 'Platforms[\\/]iOS[\\/].*(NativeStorePurchaseService|ReservationNotifications)\.cs$') {
        throw "Unexpected TestFlight profile for build $Build."
    }
}

try {
    $normal = Read-TestFlightProfile
    if ($normal.Properties.DefineConstants -match 'TESTFLIGHT_MAIN' -or
        $normal.Items.NativeReference.Identity -notcontains 'probe.xcframework' -or
        !($normal.Items.Compile.Identity -match 'Platforms[\\/]iOS[\\/]Services[\\/]NativeStorePurchaseService\.cs$')) {
        throw 'Regular iOS must keep the StoreKit implementation.'
    }

    Assert-TestFlightProfile (Read-TestFlightProfile '-p:TravelCompanionTestFlightBuild=68') '68'
    [IO.File]::WriteAllText($fixture, "  68`r`n")
    Assert-TestFlightProfile (Read-TestFlightProfile) '68'
    Assert-TestFlightProfile (Read-TestFlightProfile '-p:TravelCompanionTestFlightBuild=69') '69'
    $debug = Read-TestFlightProfile '-p:Configuration=Debug'
    $beta = Read-TestFlightProfile @('-p:TargetFramework=net10.0-android', '-p:TravelCompanionBeta=true',
        '-p:TravelCompanionBetaApiBaseUrl=https://beta.invalid')
    if ($debug.Properties.DefineConstants -match 'TESTFLIGHT_MAIN' -or
        $beta.Properties.DefineConstants -match 'TESTFLIGHT_MAIN' -or $beta.Properties.DefineConstants -notmatch 'INTERNAL_BETA' -or
        $beta.Properties.ApplicationId -cne 'com.yuku.travelcompanion.beta' -or
        $beta.Properties.TravelCompanionApiBaseUrl -cne 'https://beta.invalid') { throw 'Profile leaked into Debug or Android.' }

    Read-TestFlightProfile '-p:TravelCompanionApiBaseUrl=https://beta.invalid' 'main HTTPS API'
    Read-TestFlightProfile '-p:ApplicationId=com.yuku.travelcompanion.review' 'main app identifier'
    Read-TestFlightProfile '-p:TravelCompanionInternalTesting=true' 'requires iOS Release'
    Read-TestFlightProfile '-p:TravelCompanionBeta=true' 'requires iOS Release'
    Read-TestFlightProfile @('-p:TravelCompanionTestFlightBuild=68', '-p:Configuration=Debug') 'requires iOS Release'
    Read-TestFlightProfile @('-p:TravelCompanionTestFlightBuild=68', '-p:TargetFramework=net10.0-android') 'requires iOS Release'
    Read-TestFlightProfile '-p:ApplicationVersion=70' 'positive integer'
    Read-TestFlightProfile '-p:TravelCompanionTestFlightBuild=1.2' 'positive integer'
    foreach ($invalid in @('', '0', '6x8', '<Project />')) {
        [IO.File]::WriteAllText($fixture, $invalid)
        Read-TestFlightProfile -ExpectedError 'positive integer'
    }
    Write-Output 'TestFlight profile checks passed (MSBuild evaluation only).'
}
finally {
    if (Test-Path -LiteralPath $fixture) { Remove-Item -LiteralPath $fixture }
}
