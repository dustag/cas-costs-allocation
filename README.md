# Frais CAS

A .NET MAUI 11 app (Android, iOS, Windows) that splits the costs of a Swiss Alpine Club (SAC/CAS) tour or course
according to art. 8 of the tour rules ("Financial provisions and expenses").

The app itself is available in French, German and Italian. Interface labels below are quoted in French.

## Features

- **Courses (tours)**: each settlement is saved (one JSON file per tour) and can be duplicated or deleted.
- **People**: typed in or picked from the address book; checkboxes « CdC » (tour leader), « Voiture » (car) and
  « Autonome » (travels to the start on their own). The « + Saisir une personne » button opens a form
  (name, phone, e-mail).
- **Expenses**:
  - cars: km × the section's rate (CHF 0.50/km by default) + parking/tolls;
  - the leaders' overnight stays, capped per night by the section (art. 8.4);
  - the leaders' public transport, at half-fare (art. 8.3);
  - mountain guide;
  - other expenses, split among the participants or among everyone.
- **Sections**: parameters specific to each section (km rate, overnight cap, rounding, whether leaders are exempt,
  car share of autonomous participants). They are copied into the tour, so older settlements do not change when the
  section is edited.
- **Settlement**: details, share per person, transfers (minimal number of payments, rounded to CHF 0.05).
- **Sending**: image of the settlement through the share sheet (WhatsApp, Messages, e-mail…), e-mail with the
  image attached, text by WhatsApp or SMS.
- **TWINT**: copies the amount and opens the TWINT app (see limitations below).
- **Languages**: French, German, Italian (or the device language).
- **Style**: colours and font of sac-cas.ch (red `#E30613`, grey `#333333`/`#706F6F`, Hind font).

## Calculation rules

1. Each expense is paid by one person (the driver for a car, the leader for their own costs).
2. It is split equally among the **participants** (leaders are exempt, art. 8.3 and 8.4), or among **everyone** if
   the section says so (cars, guide) or if an "other" expense is set up that way.
3. **Autonomous participants** (« Autonome », common practice in many sections): a participant who travels to the
   start on their own only pays their part of the leaders' car costs. The car costs are divided by the number of
   people travelling (leaders included); each travelling participant pays their share, and the leaders' share is
   split among all participants, including the autonomous ones.
   Example: 1 leader and 5 participants in 2 cars for CHF 108.– and 1 autonomous participant:
   CHF 18.– per traveller; the leader's CHF 18.– is split among the 6 participants (CHF 3.– each).
   Each travelling participant pays CHF 21.–, the autonomous one CHF 3.–.
   The leaders' other costs (overnight stays, public transport) are still split among all participants.
   Section setting « Les autonomes paient leur part des voitures des CdC » (on by default): when off, autonomous
   participants pay nothing for the cars and the leaders' share is split among the travelling participants.
4. Balance = amount advanced − share due. Transfers go from debtors to creditors.

## Adding an expense type

1. Add a value to `ExpenseKind` and a class derived from `Expense` in `src/FraisCAS.Core/Models/Expenses.cs`,
   with its `[JsonDerivedType]` attribute.
2. Add the case to `CourseEditViewModel.AddExpenseAsync`, and to `ExpenseItemViewModel` for editing.
3. Add the `Kind_<Name>` key to the three `Resources/Strings/AppResources*.resx` files.

## Building

Requirements: .NET 11 SDK and the MAUI workload (`dotnet workload install maui`).

```powershell
dotnet test tests/FraisCAS.Core.Tests                                  # calculation tests
dotnet build src/FraisCAS.App -f net11.0-windows10.0.19041.0 -t:Run   # Windows
dotnet build src/FraisCAS.App -f net11.0-android -t:Run               # Android (emulator or device)
```

On Windows, running the packaged app (MSIX) requires Windows **developer mode**. Without it, run the unpackaged
build:

```powershell
dotnet build src/FraisCAS.App -f net11.0-windows10.0.19041.0 -p:WindowsPackageType=None
& "$env:LOCALAPPDATA\FraisCAS\build\FraisCAS.App\bin\Debug\net11.0-windows10.0.19041.0\win-x64\FraisCAS.App.exe"
```

On Windows, `Directory.Build.props` puts the `bin` and `obj` folders in `%LOCALAPPDATA%\FraisCAS\build`, outside
the OneDrive folder, so that they are not synchronised.

Android also needs the Android SDK and a JDK (Visual Studio installs them, or
`dotnet build src/FraisCAS.App -f net11.0-android -t:InstallAndroidDependencies -p:AcceptAndroidSDKLicenses=True`).
iOS needs a Mac with Xcode, locally; without a Mac, GitHub Actions builds it (see below).

## Continuous integration

`.github/workflows/build.yml` runs on every push to `master`, on pull requests and on demand:

- **test**: unit tests of the calculator;
- **windows**: unpackaged, self-contained build, published as the `FraisCAS-windows-x64` artifact
  (unzip and run `FraisCAS.App.exe`);
- **android**: release APK signed with the debug key, published as the `FraisCAS-android` artifact
  (to sideload, not for the Play Store);
- **ios**: compiles the iOS code (C# only) on a Windows runner. A full iOS build needs Xcode 27.3, which the
  GitHub macOS runners do not have yet. Installing on an iPhone (TestFlight) will also need an Apple Developer
  account, a certificate and a provisioning profile.

## UI self-test (Debug)

If the `FRAISCAS_SELFTEST` environment variable contains a folder, the app (Debug build) creates a sample tour,
visits every page in French, German and Italian, saves an image of each page and of the settlement, writes
`selftest.log`, deletes the sample tour and exits. Code: `src/FraisCAS.App/SelfTest.cs`.

On Android (no environment variable possible), create the trigger file and launch the app; the results are in
`files/selftest`:

```bash
adb shell run-as ch.dustag.cascostsallocation touch files/selftest.request
adb shell monkey -p ch.dustag.cascostsallocation -c android.intent.category.LAUNCHER 1
adb shell run-as ch.dustag.cascostsallocation cat files/selftest/selftest.log
```

Crashes are logged to `crash.log`, in the app's data folder.

## Known limitations

- **TWINT** has no public API for payments between individuals: a transfer or money request cannot be prefilled.
  The app copies the amount and opens TWINT (Android: `ch.twint.payment` app; iOS: `twint-issuerN://` schemes);
  the user then picks "Send" or "Request". Not every bank's TWINT app may be detected.
- On Windows, the settlement image may only contain the visible part of the screen if the page scrolls
  (to be checked).
- The overnight cap is not prefilled: enter the amount from your section's annual programme.
- On Windows, the « Depuis les contacts » button is hidden: the MAUI contact picker needs an MSIX package, and the
  Windows contact store is empty on most Windows 11 machines.
