Pill 1.0.1 — hover behavior and cleanup release.

This build keeps the same capsule, weather, tray menu, installer and signed OTA update flow, with a small interaction fix and project cleanup.

What changed:

- Hover expansion is now deliberate: the capsule expands only after the pointer stays on it for about 1.5 seconds. A quick click on the collapsed capsule no longer expands it, so accidental taps don't pop the panel open.
- After a click, hover-expand is re-armed only after the pointer settles again, preventing pass-through clicks near the top edge from triggering an unwanted expand.
- Removed leftover temporary scripts and local build artifacts from the project.
- Version bumped to 1.0.1 for the app and installer.
- Installer version display is normalized to three components, so this build shows `Version 1.0.1`.
- Added `-SingleFile` publishing: one self-contained Windows installer with the app payload embedded.

Install with Pill.Installer.exe or Pill.exe --install. Updates remain available only in installed builds.
