# Frais CAS

A .NET MAUI 11 app (Android, iOS, Windows) that splits the costs of a Swiss Alpine Club (SAC/CAS) tour or course
according to the rules of each section. Yverdon, Neuchâtel and Morges are built in.

The app itself is available in French, German and Italian. Interface labels below are quoted in French.

## Features

- **Courses (tours)**: each settlement is saved (one JSON file per tour) and can be duplicated or deleted. A tour can
  last several days (optional end date). The list shows the upcoming tours first, the next one at the top, and the
  past ones in an archive section below.
- **Online mode** (optional, off by default, asks for consent): a tour can be shared with its members through a
  personal QR code per person; only the CdC can change it. The server ([server/](server/), Cloudflare Workers + D1)
  only stores numbers and roles: names, contacts and texts are end-to-end encrypted with a key that travels in the
  QR codes only.
- **People**: typed in or picked from the address book; checkboxes « CdC » (tour leader), « Voiture » (car) and
  « Autonome » (travels to the start on their own). The « + Saisir une personne » button opens a form
  (name, phone, e-mail).
- **Expenses**:
  - cars: km × the section's rate (CHF 0.50/km by default) + parking/tolls;
  - the leaders' overnight stays, capped per night by the section;
  - the leaders' public transport, at half-fare;
  - the leaders' ski lifts, at half-fare;
  - mountain guide;
  - other expenses, split among the participants or among everyone.
- **Sections**: parameters specific to each section (km rate, overnight cap, rounding, whether leaders are exempt,
  car share of autonomous participants, reimbursement of the leaders by the section, Casco). Yverdon, Neuchâtel
  and Morges are built in with the settings of their rules (Morges: CHF 0.70/km, leaders pay their own overnight
  stays and their share of the guide); they are added on first launch and can be edited or deleted. They are copied into the tour, so older settlements do not change when the
  section is edited. A section can be exported to a small JSON file and sent to someone else, who imports it from
  the section list, or simply opens with Frais CAS (Android and iOS: tap the file in WhatsApp, Mail or a file
  manager); importing a section whose name already exists replaces its parameters only after confirmation.
- **Settlement**: details, share per person, transfers (minimal number of payments, rounded to the nearest franc by default). A tour
  can instead route every payment through the main leader, who collects the debts and pays back those who advanced
  money.
- **Sending**: image of the settlement through the share sheet (WhatsApp, Messages, e-mail…), e-mail with the
  image attached, text by WhatsApp or SMS.
- **TWINT**: copies the amount and opens the TWINT app (see limitations below).
- **Guided tour**: on the first launch (or from Settings), the screen is dimmed except the element being explained;
  the tour asks the user to create their section if it is missing, then a tour with a participant, a CdC and a car,
  and ends on the settlement.
- **Languages**: French, German, Italian (or the device language).
- **Style**: colours and font of sac-cas.ch (red `#E30613`, grey `#333333`/`#706F6F`, Hind font).

## Calculation rules

1. Each expense is paid by one person (the driver for a car, the leader for their own costs).
2. It is split equally among the **participants** (leaders are exempt), or among **everyone** if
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

### Leaders reimbursed by the section (e.g. Neuchâtel)

Section setting « Les frais des CdC sont remboursés par la section », following the Neuchâtel
« Règlement sur le défraiement des chef.fe.s de course et de leurs adjoint.e.s » (v1.2, 1.6.2026) and its
« Aide-mémoire pour l'organisateur·trice d'une course »:

- the leaders' own costs (public transport and ski lifts at half-fare, overnight stays at a flat rate per night,
  limited per person and course) are not shared by the participants: they are claimed from the section (art. 6);
- car costs are split per head among everyone who travelled, leaders included; the leaders claim their share;
- every participant pays the main leader (the first leader of the list) a contribution per day of a technical
  course (art. 9, checkbox « Course technique » on the course);
- the settlement shows the claim as entered in the DropTour course report: leaders' costs − Casco − contributions.
  A positive total is reimbursed by the section to the main leader, who pays the deputies their share (art. 8d);
  a negative total is paid by the main leader to the section (art. 8e).

The Casco (vehicle damage fund, « Autres réglages » of the section) is paid to the main leader by everyone who
rode in the cars, leaders included; with the section reimbursement it is deducted from the claim, otherwise the
settlement says that the main leader pays it to the section.

The amounts (contribution, Casco, flat rate per night, maximum per person) are section settings
(Neuchâtel: CHF 5, 1, 70 and 350). The unit tests reproduce the three examples of the section's webinar
(Weissmies 270.40, Mariannehubel 18.50, Alpiglemäre −16.71; the webinar rounds the car share up to the franc
and gets −16). The section's rounding step applies to the claim total and the payments.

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
- **android**: release APK (`FraisCAS-android` artifact, to sideload) and Android App Bundle
  (`FraisCAS-android-aab` artifact, to upload to the Play Console), signed with the upload key
  (see "Android signing" below), or with the debug key when the secrets are missing;
- **ios**: full build on the `xcode-27` macOS runner (the .NET 11 iOS workload needs Xcode 27). With the signing
  secrets (see "iOS signing" below), publishes the `FraisCAS-ios-ipa` artifact, an `.ipa` signed for the App Store
  (upload it to App Store Connect with Apple's Transporter app, then distribute it through TestFlight); without
  them, builds for the simulator, unsigned.

### Android signing

Google Play only accepts a bundle signed with your upload key. Create it once and keep the keystore and
its passwords safe outside the repository (with Play App Signing, a lost upload key can be reset through
the Play Console):

```
keytool -genkeypair -v -keystore upload.keystore -alias upload -keyalg RSA -keysize 4096 -validity 10000
```

Then add four repository secrets (Settings › Secrets and variables › Actions):

| Secret | Value |
| --- | --- |
| `ANDROID_KEYSTORE_BASE64` | the keystore encoded in Base64 (`base64 -w0 upload.keystore`) |
| `ANDROID_KEYSTORE_PASSWORD` | the keystore password |
| `ANDROID_KEY_ALIAS` | the key alias (`upload` above) |
| `ANDROID_KEY_PASSWORD` | the key password (same as the keystore password with a PKCS12 keystore) |

Each upload to Google Play needs a higher build number: increase `ApplicationVersion` in
`src/FraisCAS.App/FraisCAS.App.csproj`.

### iOS signing

The App Store build needs an **Apple Distribution** certificate and an **App Store** provisioning profile. Both
can be made without a Mac:

1. Create a private key and a certificate signing request (keep the key safe, outside the repository):
   ```
   openssl genrsa -out apple_distribution.key 2048
   openssl req -new -key apple_distribution.key -out apple_distribution.csr -subj "/CN=FraisCAS distribution/C=CH"
   ```
2. In the Apple Developer portal (Certificates, IDs & Profiles), create an **Apple Distribution** certificate
   from the CSR and download it (`apple_distribution.cer`).
3. Combine the certificate and the key into a `.p12` (`-legacy`: macOS refuses the default OpenSSL 3 encryption):
   ```
   openssl x509 -inform DER -in apple_distribution.cer -out apple_distribution.pem
   openssl pkcs12 -export -legacy -inkey apple_distribution.key -in apple_distribution.pem -out apple_distribution.p12
   ```
4. Register the App ID `ch.dustag.cascostsallocation` (Identifiers; In-App Purchase is enabled by default), then
   create an **App Store Connect** distribution profile for it with the certificate above (Profiles), and
   download it (`.mobileprovision`).

Then add three repository secrets:

| Secret | Value |
| --- | --- |
| `IOS_CERTIFICATE_P12_BASE64` | the `.p12` encoded in Base64 (`base64 -w0 apple_distribution.p12`) |
| `IOS_CERTIFICATE_PASSWORD` | the `.p12` password |
| `IOS_PROVISIONING_PROFILE_BASE64` | the profile encoded in Base64 (`base64 -w0 FraisCAS_AppStore.mobileprovision`) |

The certificate expires after one year: renew it (new CSR), then update the two certificate secrets and the profile
(a profile is tied to its certificate). The **Apple Development** certificate is only needed to debug on an iPhone
from a Mac. Like Google Play, App Store Connect needs a higher `ApplicationVersion` for each upload.

## Privacy

The app collects no data; the optional online mode stores shared tours with their personal data end-to-end
encrypted. See [PRIVACY.md](PRIVACY.md) (French, German, Italian, English), which is also the privacy policy URL of
the Play Store listing.

## Google Play listing

`store/` holds what the Play Console needs:

- `play-store-listing.csv`: title, short and full description in French, German and Italian;
- `icon-512.png` (app icon) and `feature-graphic-<language>.png` (1024 x 500);
- `screenshots/<language>/`: phone screenshots, 1080 x 2160, generated and not versioned (see below).

The screenshots are taken by `store/screenshots.sh` with the fictional demo courses of `store/demo`, on an
emulator running a Debug build of the app (the script replaces the app data). Run it locally, or on GitHub:
Actions › Screenshots › Run workflow; the screenshots are in the `FraisCAS-screenshots` artifact.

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

## Feedback

Report a problem or ask for an adaptation (for example the rules of your section) by opening an
[issue](https://github.com/dustag/cas-costs-allocation/issues/new/choose). The two issue forms are in
`.github/ISSUE_TEMPLATE`. The buttons in Settings › Feedback open them, with the app version and platform already filled in.

## Support

Frais CAS is free, with no ads and no account. Tips help pay the store fees (Google Play, Apple Developer Program):

- **Android and iOS**: Settings › Feedback offers three tips through the store's in-app purchase ("Un café",
  "Un repas", "Une nuitée en cabane"), because Google Play and the App Store require their own billing for money
  given to the developer inside an app. They are consumable products that unlock nothing, with the ids `tip_small`,
  `tip_medium` and `tip_large`, to be created in the Play Console and in App Store Connect (`TipService`). Only the tips the store lists are shown,
  so the section stays hidden until the products exist.
- **Windows and the repository**: [GitHub Sponsors](https://github.com/sponsors/dustag); `.github/FUNDING.yml` adds
  the "Sponsor" button to the repository.

## Known limitations

- **TWINT** has no public API for payments between individuals: a transfer or money request cannot be prefilled.
  The app copies the amount and opens TWINT (Android: `ch.twint.payment` app; iOS: `twint-issuerN://` schemes);
  the user then picks "Send" or "Request". Not every bank's TWINT app may be detected.
- On Windows, the settlement image may only contain the visible part of the screen if the page scrolls
  (to be checked).
- The overnight cap is not prefilled: enter the amount from your section's annual programme.
- On Windows, the « Depuis les contacts » button is hidden: the MAUI contact picker needs an MSIX package, and the
  Windows contact store is empty on most Windows 11 machines.
