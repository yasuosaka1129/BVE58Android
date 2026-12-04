# BVE route package import (Unity)

The Unity runtime includes `BveRoutePackageInstaller` for installing a BVE route ZIP into the application's private storage.

## Runtime API

```csharp
BveRoutePackageInstaller.InstallResult result =
    BveRoutePackageInstaller.InstallZip(zipPath);

if (result.Success)
{
    // Scenario is preferred automatically; otherwise the first Map file is selected.
    string entryPoint = result.EntryPointPath;
}
else
{
    // Show result.Diagnostics to the user.
}
```

Installed files are placed under:

```
Application.persistentDataPath/BVE/Imported/<package-name>_<unique-id>/
```

The installer preserves the ZIP's directory layout so relative BVE references (vehicle, object, sound, texture, station list, and included map files) can resolve after extraction.

## Safety checks

- Rejects absolute paths, parent-directory traversal, and paths escaping the package directory.
- Rejects symbolic links and duplicate file paths.
- Limits the archive to 100,000 entries and 2 GiB of declared uncompressed data.
- Requires at least one text file whose first line identifies a BVE Scenario or Map.
- Deletes the partially extracted directory if installation fails.

## Current limitation

This is the package installation layer, not the Android document-picker UI. A caller must first obtain a ZIP path (for example, through an Android Storage Access Framework picker) and then pass that path to `InstallZip`. The Unity scene's current preview bootstrap still loads the configured route path; wiring a picker and route-selection screen is the next integration step.
