# Mobile test builds

Every push to main starts **Mobile builds** independently of the Railway workflow.
The two jobs check out the triggering commit, install the locked dependencies,
build the React UI, and sync its local assets with Capacitor. Both check every
Vite output file in the final package before uploading. No staging token, signing
secret or store account is needed. A failed mobile job does not block Railway.
Use **Actions → Mobile builds → Run workflow** for a manual rebuild once the
workflow is on the default branch.

Download the artifact named for the platform and full commit SHA from the run
summary within 14 days, then extract GitHub's artifact archive:

- **Android:** install `app-debug.apk` on a test device with `adb install -r app-debug.apk`.
  Hosted runners use ephemeral debug signing keys: updating an APK from a
  different run may require uninstalling the previous test app, which clears its data.
- **iOS:** on a Mac with a compatible Xcode simulator, extract
  `OriginVault-simulator.zip` with Archive Utility or `ditto -x -k`. Boot the
  simulator, run `xcrun simctl install booted App.app`, then
  `xcrun simctl launch booted org.originvault.workspace`. This is not a signed
  IPA and cannot be installed on a physical iPhone or submitted to TestFlight.

## Reproduce locally

From the frontend directory, use Node 24, run `npm ci` and `npm run build`, then
`npx --no-install cap sync android` or `npx --no-install cap sync ios`.
The native projects are source-controlled; do not run `cap add` on every build.
For Android use JDK 21, Android SDK 36 and the included Gradle wrapper
(`sh gradlew :app:assembleDebug` inside the Android directory, or
`gradlew.bat :app:assembleDebug` on Windows). For iOS use macOS and Xcode 26+
with the App scheme and an iOS simulator destination. See the workflow for
the exact commands. Do not package private demo data or local environment files.

## Scope

These builds package the frontend, not the API. The WebView serves bundled
assets; there is no remote start URL or embedded production credential.
The workspace currently requires a same-origin API session, so authenticated
mobile workflows are not enabled by this packaging change. Public QR links
must resolve to a shareable web origin before distribution. No app is
automatically published to an app store and neither job deploys to Railway.
