# pwa-and-settings Specification

## Purpose
How the app installs, works offline, updates itself and is built and deployed, plus the general Settings page (appearance and About). Implemented in `Client/wwwroot/service-worker*.js`, `Client/wwwroot/js/pwa-update.js`, `Client/wwwroot/js/theme-sync.js`, `Client/wwwroot/manifest.webmanifest`, `Client/Services/PwaUpdateService.cs`, `Client/Pages/Settings.razor` and `.cloudflare/build.sh`.

## Requirements

### Requirement: Installable app
The app SHALL ship a web app manifest named "P4nda Tracker" (short name "Tracker") with standalone display, theme colour `#03173d` and 192px and 512px icons, so it can be installed as a PWA.

#### Scenario: Install
- **WHEN** a supporting browser offers to install the site
- **THEN** it installs as a standalone app called "P4nda Tracker"

### Requirement: Offline cache
The published service worker SHALL pre-cache the app's assets from the build's asset manifest (with integrity hashes) in a cache named `offline-cache-{version}`, delete older `offline-cache-` caches on activation and take control of open pages. The development service worker SHALL NOT cache anything.

#### Scenario: Old cache removed
- **WHEN** a new version's service worker activates
- **THEN** the previous version's `offline-cache-` cache is deleted

### Requirement: Offline support
For GET requests the published service worker SHALL serve from the cache first and fall back to the network, and SHALL answer navigation requests with the cached `index.html`, except for asset URLs and URLs containing `/api/` or `/.auth/`.

#### Scenario: Offline launch
- **WHEN** the installed app is opened without a network connection
- **THEN** it loads from the cache and the user can track doses

### Requirement: Update detection
The client SHALL detect a new version when a service worker is waiting or finishes installing while a page is controlled, and SHALL check for updates every 5 minutes. Settings SHALL show "A new version is available!" with **Reload to update**, or "You're up to date.", and a **Check for Updates** button that shows "Checking..." for 3 seconds.

#### Scenario: New version published
- **WHEN** a new version is deployed and the browser downloads it
- **THEN** Settings shows the update notice

### Requirement: Applying an update
**Reload to update** SHALL tell the waiting service worker to skip waiting and reload the page once the new worker takes control. When no worker is waiting it SHALL simply reload.

#### Scenario: Reload to update
- **WHEN** the user selects **Reload to update**
- **THEN** the app reloads running the new version

### Requirement: Appearance
Settings SHALL offer Auto, Light and Dark themes, stored by Fluent UI in localStorage key `fluentui-blazor:theme-settings`, with Auto following the device setting. The Bootstrap colour mode SHALL be applied from the stored mode before the app loads, to avoid a flash of the wrong theme, and kept in step with Fluent UI's theme afterwards.

#### Scenario: Dark mode chosen
- **WHEN** the user selects **Dark** and later reopens the app
- **THEN** the app opens in dark mode without a light flash

### Requirement: Version display
Settings SHALL show the app version from the client assembly's informational version, or "Unknown".

#### Scenario: About section
- **WHEN** the user opens Settings
- **THEN** the About card shows the version

### Requirement: Build and deployment gate
The Cloudflare build SHALL install .NET 11 and the wasm-tools workload, run the `Shared.Tests` suite in Release and publish the client only if every test passes. Published static assets SHALL be served with `Cache-Control: public, max-age=3600`.

#### Scenario: Failing test
- **WHEN** a shared test fails during the Cloudflare build
- **THEN** the client is not published
