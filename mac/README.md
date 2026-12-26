# PARAFAC Studio for Mac

A SwiftUI app that uses the same C# engine (`src/ParafacStudio.Core`) as the Windows app. The engine is packed inside the app as `Contents/Helpers/parafac-bridge`, so users do not need .NET. See `src/ParafacStudio.Bridge/README.md` for how the two talk to each other.

## Build

You need a Mac with Apple silicon, Xcode 16 or newer, and the .NET 10 SDK (`brew install dotnet@10`).

Open `mac/ParafacStudio.xcodeproj` and press Run (choose your own team under Signing & Capabilities), or build without an Apple account:

```sh
xcodebuild -project mac/ParafacStudio.xcodeproj -scheme ParafacStudio -configuration Release -derivedDataPath dist/mac build CODE_SIGN_STYLE=Manual CODE_SIGN_IDENTITY=- DEVELOPMENT_TEAM=
open "dist/mac/Build/Products/Release/PARAFAC Studio.app"
```

The app runs on macOS 15 or newer.

## Help

The text comes from `src/ParafacStudio.Core/Guide.cs`, like in the Windows app. `src/ParafacStudio.Bridge/MacHelp.cs` changes the lines that describe something the Mac app does in another way. The bridge test says so when a changed line no longer fits.

## How the Mac app differs from the Windows app

- PNG, TIFF and JPG files, and the PDF of the report, are made with macOS (`Export.swift`) instead of WPF and Edge. The Word file is written by the engine, with images that the app makes.
- Light and dark are chosen in the View menu.
- The start screen takes a data folder directly (`DataFolder.swift`). There is no separate New Project, and the folders Samples, Blanks and so on are not made. The app reads the folder again when files were added and you come back to the Files page. If a data folder is read-only, the project goes into `Documents/PARAFAC Studio`.
- A normal build is for your own Mac only. See below for a file that others can open.

## Release

The easiest way is Xcode, signed in to a paid Apple Developer account:

1. Product > Archive.
2. In the Organizer: Distribute App > Direct Distribution. Xcode makes the Developer ID certificate when needed and sends the app to Apple.
3. When it is ready, press Export Notarized App, and put the app in a disk image together with a link to Applications.

Name the disk image `PARAFAC_Studio_Mac.dmg` and publish it in a release with its own tag, such as `mac-v1.4.0`, not marked as latest. The workflow `.github/workflows/downloads.yml` then copies it into the latest release, where the websites and the README look for it. It also adds the Mac file to every new Windows release that has none. GitHub may need a minute until the link works.

`mac/release.sh` is meant to do the same without Xcode's windows. It needs a "Developer ID Application" certificate with its key on this Mac, and a login for Apple's notary service, stored with `xcrun notarytool store-credentials parafac`. Its notarizing steps have not been used yet. `mac/release.sh --try` signs with an "Apple Development" certificate and does not contact Apple. Use it to test the strict signing rules.

The engine uses the .NET runtime of Microsoft from nuget.org. The one of Homebrew needs libraries that other Macs do not have, and the build stops if the engine needs any such library.
