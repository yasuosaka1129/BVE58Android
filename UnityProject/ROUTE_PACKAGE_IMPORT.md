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
    FindObjectOfType<BVE.Unity.BveMapPreviewBootstrap>()
        .LoadRoutePreviewFromPath(entryPoint);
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

The installer and preview-loader connection are implemented, but the Android document-picker UI and route-selection screen are not yet implemented. A caller must first obtain a ZIP path (for example, through an Android Storage Access Framework picker), pass it to `InstallZip`, and then pass the returned `EntryPointPath` to `LoadRoutePreviewFromPath`.
