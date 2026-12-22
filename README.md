# Frais CAS

Application .NET MAUI 11 (Android, iOS, Windows) pour répartir les frais d'une course ou d'un cours du CAS,
selon l'art. 8 du règlement des courses (« Dispositions financières et défraiement »).

## Fonctions

- **Courses** : chaque décompte est enregistré (un fichier JSON par course), peut être dupliqué ou supprimé.
- **Personnes** : saisie libre ou depuis le carnet d'adresses ; cases « CdC » (chef de course), « Voiture » et « Autonome » (se rend au départ par ses propres moyens).
  Le bouton « + Saisir une personne » ouvre un formulaire (nom, téléphone, e-mail).
- **Frais** :
  - voitures : km × indemnité de la section (0.50 CHF/km par défaut) + parking/péage ;
  - nuitées des CdC, plafonnées par nuit selon la section (art. 8.4) ;
  - transports publics des CdC, au demi-tarif (art. 8.3) ;
  - guide de montagne ;
  - autres frais, répartis entre les participants ou entre tous.
- **Sections** : paramètres propres à chaque section (indemnité km, plafond nuitée, arrondi, CdC exonérés ou non, part des autonomes).
  Ils sont copiés dans la course, pour que les anciens décomptes ne changent pas si la section est modifiée.
- **Décompte** : détail, part par personne, remboursements (nombre minimal de virements, arrondis aux 5 ct.).
- **Envoi** : image du décompte via la feuille de partage (WhatsApp, Messages, e-mail…), e-mail avec image jointe,
  texte par WhatsApp ou SMS.
- **TWINT** : copie le montant et ouvre l'app TWINT (voir limites ci-dessous).
- **Langues** : français, allemand, italien (ou langue du téléphone).
- **Style** : couleurs et police de sac-cas.ch (rouge `#E30613`, gris `#333333`/`#706F6F`, police Hind).

## Règles de calcul

1. Chaque frais est payé par une personne (le conducteur pour une voiture, le CdC pour ses frais).
2. Il est réparti à parts égales entre les **participants** (les CdC sont exonérés, art. 8.3 et 8.4),
   ou entre **tous** si la section le prévoit (voitures, guide) ou si le frais « autre » est configuré ainsi.
3. **Autonome** (usage de nombreuses sections) : un participant qui se rend au départ par ses propres
   moyens ne paie que sa part des frais de voiture des CdC. Les frais de voiture sont divisés par le nombre de
   personnes du déplacement (CdC compris) ; chaque participant du déplacement paie sa part, et la part des CdC est
   répartie entre tous les participants, y compris ceux venus par leurs propres moyens.
   Exemple : 1 CdC et 5 participants en 2 voitures pour CHF 108.– et 1 participant par ses propres moyens :
   18.– par personne du déplacement ; les 18.– du CdC sont répartis entre les 6 participants (3.– chacun).
   Chaque participant du déplacement paie 21.–, celui venu par ses propres moyens 3.–.
   Les autres frais des CdC (nuitées, transports publics) restent répartis entre tous les participants.
   Réglage de section « Les autonomes paient leur part des voitures des CdC » (activé par défaut) : désactivé,
   les autonomes ne paient rien pour les voitures et la part des CdC est répartie entre les participants du déplacement.
4. Solde = montant avancé − part due. Les virements vont des débiteurs vers les créanciers.

## Ajouter un type de frais

1. Ajouter une valeur à `ExpenseKind` et une classe dérivée de `Expense` dans
   `src/FraisCAS.Core/Models/Expenses.cs`, avec son attribut `[JsonDerivedType]`.
2. Ajouter le cas dans `CourseEditViewModel.AddExpenseAsync`, et dans `ExpenseItemViewModel` pour la saisie.
3. Ajouter la clé `Kind_<Nom>` dans les trois fichiers `Resources/Strings/AppResources*.resx`.

## Compiler

Prérequis : SDK .NET 11 et la charge de travail MAUI (`dotnet workload install maui`).

```powershell
dotnet test tests/FraisCAS.Core.Tests                                  # tests du calcul
dotnet build src/FraisCAS.App -f net11.0-windows10.0.19041.0 -t:Run   # Windows
dotnet build src/FraisCAS.App -f net11.0-android -t:Run               # Android (émulateur ou appareil)
```

Sous Windows, le lancement de l'app packagée (MSIX) exige le **mode développeur** de Windows. Sans lui, lancer la
version non packagée :

```powershell
dotnet build src/FraisCAS.App -f net11.0-windows10.0.19041.0 -p:WindowsPackageType=None
& "$env:LOCALAPPDATA\FraisCAS\build\FraisCAS.App\bin\Debug\net11.0-windows10.0.19041.0\win-x64\FraisCAS.App.exe"
```

Sous Windows, `Directory.Build.props` place les dossiers `bin` et `obj` dans `%LOCALAPPDATA%\FraisCAS\build`,
hors du dossier OneDrive, pour qu'ils ne soient pas synchronisés.

Android demande en plus le SDK Android et un JDK (Visual Studio les installe, ou
`dotnet build src/FraisCAS.App -f net11.0-android -t:InstallAndroidDependencies -p:AcceptAndroidSDKLicenses=True`).
Pour iOS, il faut un Mac avec Xcode (ou Visual Studio associé à un Mac).

## Auto-test de l'interface (Debug)

Si la variable d'environnement `FRAISCAS_SELFTEST` contient un dossier, l'app (compilée en Debug) crée une course
d'exemple, parcourt toutes les pages en français, allemand et italien, enregistre une image de chaque page et du
décompte, écrit `selftest.log`, supprime la course d'exemple puis se ferme. Code : `src/FraisCAS.App/SelfTest.cs`.

Sur Android (pas de variable d'environnement possible), créer le fichier déclencheur puis lancer l'app ;
les résultats sont dans `files/selftest` :

```bash
adb shell run-as ch.dustag.cascostsallocation touch files/selftest.request
adb shell monkey -p ch.dustag.cascostsallocation -c android.intent.category.LAUNCHER 1
adb shell run-as ch.dustag.cascostsallocation cat files/selftest/selftest.log
```

Les plantages sont journalisés dans `crash.log`, dans le dossier de données de l'app.

## Limites connues

- **TWINT** n'offre pas d'API publique pour les paiements entre particuliers : impossible de pré-remplir un envoi
  ou une demande d'argent. L'app copie le montant et ouvre TWINT (Android : app `ch.twint.payment` ; iOS : schémas
  `twint-issuerN://`) ; l'utilisateur choisit ensuite « Envoyer » ou « Demander ». Les apps TWINT des banques ne sont
  peut-être pas toutes détectées.
- Sous Windows, l'image du décompte peut ne contenir que la partie visible à l'écran si la page défile (à vérifier).
- Le plafond des nuitées n'est pas prérempli : saisissez le montant du programme annuel de votre section.
