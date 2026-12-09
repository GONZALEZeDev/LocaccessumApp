# Locaccessum

[![CI](https://github.com/GONZALEZeDev/LocaccessumApp/actions/workflows/ci.yml/badge.svg)](https://github.com/GONZALEZeDev/LocaccessumApp/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/GONZALEZeDev/LocaccessumApp)](https://github.com/GONZALEZeDev/LocaccessumApp/releases/latest)

Système d'inventaire et de réservation de matériel partagé : s'inscrire, rejoindre un
inventaire, et réserver des unités de matériel sans double réservation.

> ⚠️ **Ceci est une première version, une ébauche encore en cours de développement.** Les trois
> composants (backend, worker, frontend) sont fonctionnels de bout en bout, mais le projet n'est
> pas finalisé — l'interface reste volontairement minimale, et le durcissement production
> (rotation des secrets, TLS, etc.) n'a pas encore été fait.

Ce dépôt contient **le backend, le worker de rappels et le frontend** — une API Web .NET et sa
couche de données, un service Node.js qui envoie des rappels par e-mail, et une application web
React/TypeScript.

## Arborescence du projet

Détail de chaque fichier suivi par git, groupé par composant.

<details>
<summary><strong>Racine</strong> — configuration partagée par les 3 composants</summary>

- `.dockerignore` — fichiers exclus du contexte de build Docker (image de l'API)
- `.editorconfig` — règles de style communes (indentation, fin de ligne LF, namespaces de fichier en C#)
- `.env.example` — modèle des variables d'environnement pour `docker compose up` (placeholders volontaires, jamais de vrais secrets)
- `.gitattributes` — force les fins de ligne LF pour tous les fichiers texte, quel que soit l'OS
- `.gitignore` — fichiers/dossiers non suivis (builds, `node_modules`, `.env` réels, scratch des outils)
- `.github/workflows/ci.yml` — pipeline GitHub Actions : build + tests des 3 composants à chaque push/PR sur `main`
- `Directory.Build.props` — propriétés MSBuild communes à tous les projets .NET (cible `net10.0`, nullable activé, warnings traités comme des erreurs)
- `README.md` — ce fichier
- `docker-compose.yml` — orchestration des 4 services (`postgres`, `api`, `worker`, `frontend`)
- `docker-compose.override.yml` — expose le port Postgres (5432) en local ; non chargé en production
- `backend/Locaccessum.sln` — solution .NET regroupant les 4 projets backend
- `backend/.config/dotnet-tools.json` — déclare `dotnet-ef` comme outil local (génération des migrations)

</details>

<details>
<summary><strong>backend/Locaccessum.Api/</strong> — projet web ASP.NET Core : HTTP uniquement (contrôleurs, contrats, middlewares), délègue la persistance à Infrastructure</summary>

- `Abstractions/ICurrentUser.cs` — interface : identité de l'utilisateur authentifié (Id, Email) extraite du JWT
- `Authorization/InternalApiKeyAuthHandler.cs` — schéma d'auth « Internal » : vérifie l'en-tête `X-Internal-Api-Key` en temps constant (anti-timing-attack)
- `Authorization/InventoryPolicies.cs` — noms des 3 policies de rôle (Member/Admin/Owner)
- `Authorization/InventoryRoleHandler.cs` — résout le rôle de l'utilisateur courant sur un inventaire et vérifie qu'il atteint le seuil requis
- `Authorization/InventoryRoleRequirement.cs` — exigence de rôle minimum portée par une policy
- `Common/ApiProblem.cs` — construit les réponses d'erreur `application/problem+json` avec un code machine-readable
- `Common/CurrentUser.cs` — implémentation d'`ICurrentUser`, lit les claims du JWT
- `Common/SecurityHeadersMiddleware.cs` — ajoute les en-têtes de sécurité (CSP, X-Frame-Options, etc.) à chaque réponse
- `Common/TextSanitizer.cs` — retire les balises HTML des champs texte libres avant stockage (défense en profondeur anti-XSS)
- `Contracts/Auth/AuthResponse.cs` — réponse login/register (token + profil)
- `Contracts/Auth/LoginRequest.cs` — payload de connexion
- `Contracts/Auth/RegisterRequest.cs` — payload d'inscription
- `Contracts/Equipment/CreateEquipmentRequest.cs` — payload de création d'une unité de matériel
- `Contracts/Equipment/EquipmentResponse.cs` — représentation d'une unité de matériel
- `Contracts/Equipment/EquipmentStackResponse.cs` — vue groupée d'une pile d'unités identiques (nom + référence)
- `Contracts/Equipment/UpdateEquipmentRequest.cs` — payload de mise à jour (statut, informations...)
- `Contracts/Inventories/CreateInventoryRequest.cs` — payload de création d'un inventaire
- `Contracts/Inventories/InventoryListItemResponse.cs` — ligne de la liste « mes inventaires »
- `Contracts/Inventories/InventoryResponse.cs` — détail d'un inventaire
- `Contracts/Inventories/TransferOwnershipRequest.cs` — payload de transfert de propriété
- `Contracts/Inventories/UpdateInventoryRequest.cs` — payload de modification d'un inventaire
- `Contracts/Invitations/CreateInvitationRequest.cs` — payload d'invitation (code utilisateur + rôle)
- `Contracts/Invitations/InvitationResponse.cs` — représentation d'une invitation
- `Contracts/Members/MemberResponse.cs` — représentation d'un membre d'inventaire
- `Contracts/Members/UpdateMemberRoleRequest.cs` — payload de changement de rôle
- `Contracts/Reservations/CreateReservationRequest.cs` — payload de réservation (par équipement ou par pile nom+référence, note optionnelle)
- `Contracts/Reservations/ReservationResponse.cs` — représentation d'une réservation
- `Contracts/Reservations/UpcomingReservationResponse.cs` — vue consommée par le worker (réservations à rappeler)
- `Contracts/Reservations/UpdateReservationNoteRequest.cs` — payload de modification de la note d'une réservation
- `Contracts/Users/UserResponse.cs` — profil complet (soi-même)
- `Contracts/Users/UserSummaryResponse.cs` — profil public minimal (recherche par code)
- `Controllers/AuthController.cs` — `POST /api/auth/register`, `/login`
- `Controllers/EquipmentController.cs` — CRUD du matériel, vue groupée par pile
- `Controllers/InternalReservationsController.cs` — endpoints internes consommés par le worker (clé API, pas de JWT)
- `Controllers/InventoriesController.cs` — CRUD inventaire, transfert de propriété
- `Controllers/InvitationsController.cs` — créer/lister/accepter/refuser/révoquer une invitation
- `Controllers/MembersController.cs` — lister les membres, changer un rôle, retirer un membre
- `Controllers/ReservationsController.cs` — calendrier, création, annulation, note d'une réservation
- `Controllers/UsersController.cs` — profil courant (`/me`), recherche par code utilisateur
- `Dockerfile` — image multi-étage (build SDK → runtime ASP.NET), exposée sur le port 8080
- `Locaccessum.Api.csproj` — dépendances du projet web (JWT Bearer, Npgsql, EF Core Design)
- `Program.cs` — point d'entrée : DI, authentification, CORS, rate-limiting, pipeline HTTP
- `Properties/launchSettings.json` — profils de lancement local (`dotnet run`)
- `Services/ReservationBookingService.cs` — logique métier de réservation (verrou avisoire Postgres + contrainte d'exclusion anti-double-réservation)
- `appsettings.Development.json` — config additionnelle pour l'environnement Development
- `appsettings.json` — config de base (logging, hôtes autorisés)

</details>

<details>
<summary><strong>backend/Locaccessum.Domain/</strong> — entités et énumérations métier pures, sans dépendance externe</summary>

- `Entities/Equipment.cs` — une unité physique de matériel (nom, référence, statut)
- `Entities/Inventory.cs` — un inventaire partagé par une équipe
- `Entities/Invitation.cs` — une invitation à rejoindre un inventaire
- `Entities/Membership.cs` — l'appartenance d'un utilisateur à un inventaire, avec son rôle
- `Entities/Reservation.cs` — une réservation d'une unité de matériel sur une période, avec une note optionnelle
- `Entities/User.cs` — un compte utilisateur
- `Enums/EquipmentStatus.cs` — `Active` / `Maintenance` / `Retired`
- `Enums/InvitationStatus.cs` — `Pending` / `Accepted` / `Declined` / `Revoked`
- `Enums/MembershipRole.cs` — `Owner` / `Admin` / `Member`
- `Enums/ReservationStatus.cs` — `Confirmed` / `Cancelled`
- `Locaccessum.Domain.csproj` — projet sans dépendance NuGet

</details>

<details>
<summary><strong>backend/Locaccessum.Infrastructure/</strong> — accès aux données (EF Core/PostgreSQL) et services techniques (JWT, hachage de mot de passe)</summary>

- `Auth/IJwtTokenService.cs` — interface : émettre un JWT pour un utilisateur
- `Auth/IPasswordHasher.cs` — interface : hacher/vérifier un mot de passe
- `Auth/JwtOptions.cs` — options liées (issuer, audience, secret, durée de vie)
- `Auth/JwtTokenService.cs` — implémentation (HMAC-SHA256, claims `sub`/`email`)
- `Auth/PasswordHasher.cs` — implémentation (PBKDF2 via ASP.NET Core Identity)
- `Identity/IUserCodeGenerator.cs` — interface : générer un code utilisateur unique (`LOCA-XXXXXX`)
- `Identity/UserCodeGenerator.cs` — implémentation (alphabet sans caractères ambigus, tirage cryptographique)
- `InfrastructureServiceCollectionExtensions.cs` — point d'enregistrement DI de toute la couche (DbContext, JWT, hasher...)
- `Locaccessum.Infrastructure.csproj` — dépendances (EF Core, Npgsql, EF Core Design)
- `Persistence/Configurations/EquipmentConfiguration.cs` — mapping EF de `Equipment`
- `Persistence/Configurations/InventoryConfiguration.cs` — mapping EF de `Inventory`
- `Persistence/Configurations/InvitationConfiguration.cs` — mapping EF de `Invitation` (index d'unicité sur l'invitation en attente)
- `Persistence/Configurations/MembershipConfiguration.cs` — mapping EF de `Membership`
- `Persistence/Configurations/ReservationConfiguration.cs` — mapping EF de `Reservation` (contrainte d'exclusion GiST anti-chevauchement)
- `Persistence/Configurations/UserConfiguration.cs` — mapping EF de `User` (index unique email/code)
- `Persistence/DbSeeder.cs` — jeu de données de démonstration (alice/bob, inventaire « Atelier Démo »), uniquement en Development
- `Persistence/DesignTimeDbContextFactory.cs` — permet à `dotnet ef` de construire le `DbContext` sans lancer l'hôte
- `Persistence/LocaccessumDbContext.cs` — `DbContext` EF Core, enregistre tous les `DbSet`
- `Persistence/Migrations/20260908003150_InitialCreate.cs` (+ `.Designer.cs`) — schéma initial
- `Persistence/Migrations/20261027150637_AddReservationNote.cs` (+ `.Designer.cs`) — ajout de la colonne `note` sur les réservations
- `Persistence/Migrations/LocaccessumDbContextModelSnapshot.cs` — instantané du modèle courant (généré, sert de référence aux futures migrations)

</details>

<details>
<summary><strong>backend/Locaccessum.Tests/</strong> — suite xUnit + FluentAssertions, tests d'intégration sur un vrai PostgreSQL via Testcontainers</summary>

- `Api/EquipmentStackTests.cs` — regroupement par pile (nom+référence) et comptage par statut
- `Api/EquipmentTests.cs` — CRUD matériel, permissions, sanitization HTML du champ informations
- `Api/HealthTests.cs` — endpoint `/health`
- `Api/InternalReservationsTests.cs` — endpoints internes consommés par le worker (clé API)
- `Api/InventoriesTests.cs` — CRUD inventaire, permissions par rôle
- `Api/InventorySettingsTests.cs` — modification des réglages d'un inventaire
- `Api/InvitationsTests.cs` — cycle de vie complet d'une invitation
- `Api/LoginTests.cs` — connexion, identifiants invalides, rate-limiting
- `Api/MembersTests.cs` — gestion des membres et de leurs rôles
- `Api/RegisterTests.cs` — inscription, email dupliqué, validation, rate-limiting
- `Api/ReservationBookingTests.cs` — logique de réservation (par équipement, par pile, stack complet)
- `Api/ReservationCalendarTests.cs` — endpoint calendrier (plage de dates, filtre équipement)
- `Api/ReservationCancelTests.cs` — annulation d'une réservation et permissions
- `Api/ReservationConcurrencyTests.cs` — réservations concurrentes sur la même pile (anti-double-réservation)
- `Api/ReservationNoteTests.cs` — note de réservation : création, modification, permissions, limite de longueur
- `Api/SecurityHeadersTests.cs` — présence des en-têtes de sécurité sur les réponses
- `Api/UserSearchTests.cs` — recherche d'utilisateur par code
- `Api/UsersMeTests.cs` — profil courant, y compris le cas d'un token valide pour un utilisateur disparu
- `Auth/JwtTokenServiceTests.cs` — émission/validation de JWT
- `Auth/PasswordHasherTests.cs` — hachage/vérification de mot de passe
- `Auth/UserCodeGeneratorTests.cs` — génération et unicité du code utilisateur
- `Domain/ReservationOverlapTests.cs` — logique pure de détection de chevauchement de créneaux
- `Infrastructure/ApiFactory.cs` — `WebApplicationFactory` de test, pointée vers le Postgres partagé, réinitialisable entre tests
- `Infrastructure/DatabaseCollection.cs` — collection xUnit partageant un unique conteneur Postgres entre toutes les classes de test
- `Infrastructure/IntegrationTest.cs` — classe de base des tests d'intégration (client HTTP, helpers d'inscription/authentification)
- `Infrastructure/PostgresFixture.cs` — démarre le conteneur Postgres (Testcontainers) et applique les migrations
- `Infrastructure/TestDataFactory.cs` — helpers bas niveau (inscription, création d'inventaire) pilotant l'API réelle
- `Locaccessum.Tests.csproj` — dépendances de test (xUnit, FluentAssertions, Testcontainers, Respawn)
- `Persistence/SchemaTests.cs` — contraintes et index au niveau base de données
- `Persistence/SeederTests.cs` — cohérence du jeu de données de démonstration

</details>

<details>
<summary><strong>docs/screenshots/</strong> — captures d'écran utilisées dans ce README</summary>

- `01-register.png`, `02-dashboard.png`, `04-equipment-stack-expanded.png`, `05-reservations.png`, `06-members.png`

</details>

<details>
<summary><strong>frontend/</strong> — application React 19 / TypeScript (Vite), thème Tailwind CSS v4</summary>

- `.dockerignore` — fichiers exclus du contexte de build Docker
- `.env.example` — modèle de variable d'environnement (URL de l'API)
- `.gitignore` — exclusions spécifiques au frontend
- `Dockerfile` — image multi-étage (build Vite → nginx statique), expose le port 80
- `index.html` — point d'entrée HTML, charge les polices IBM Plex Sans/Mono
- `nginx.conf` — configuration nginx : fallback SPA + en-têtes de sécurité
- `package.json` / `package-lock.json` — dépendances npm et scripts (`dev`/`build`/`test`)
- `tsconfig.json` — configuration TypeScript de l'application (référence `tsconfig.node.json`)
- `tsconfig.node.json` — configuration TypeScript des fichiers de config (`vite.config.ts`, `vitest.config.ts`)
- `vite.config.ts` — configuration Vite (plugin React, Tailwind, port 5173)
- `vitest.config.ts` — configuration des tests (environnement jsdom, fichier de setup)
- `vitest.setup.ts` — nettoyage du DOM après chaque test (Testing Library)
- `src/App.tsx` — déclaration des routes (publiques/protégées) et du layout
- `src/main.tsx` — point d'entrée React, monte `<App />` dans `#root`
- `src/index.css` — thème Tailwind (palette pin/ambre/canevas), polices, styles globaux
- `src/vite-env.d.ts` — types globaux Vite (`import.meta.env`)
- `src/api/auth.ts` — appels `register`/`login`
- `src/api/client.ts` — client HTTP central : gestion du token, erreurs, notification de 401 global
- `src/api/client.test.ts` — tests du client HTTP
- `src/api/equipment.ts` — appels CRUD matériel
- `src/api/inventories.ts` — appels CRUD inventaire, transfert de propriété
- `src/api/invitations.ts` — appels liés aux invitations
- `src/api/members.ts` — appels liés aux membres
- `src/api/reservations.ts` — appels calendrier/réservation/annulation/note
- `src/api/users.ts` — appels profil courant et recherche par code
- `src/auth/AuthContext.tsx` — contexte React : utilisateur courant, login/register/logout, écoute des 401 globaux
- `src/auth/AuthContext.test.tsx` — tests du contexte d'authentification
- `src/auth/ProtectedRoute.tsx` — garde de route : redirige vers `/login` si non connecté
- `src/auth/PublicOnlyRoute.tsx` — garde de route : redirige vers `/` si déjà connecté
- `src/components/forms/Button.tsx` — bouton (variantes primary/secondary/danger)
- `src/components/forms/ErrorText.tsx` — affichage d'un message d'erreur de formulaire
- `src/components/forms/TextField.tsx` — champ de saisie labellisé
- `src/components/layout/AppLayout.tsx` — mise en page commune aux pages protégées (barre de nav + contenu)
- `src/components/layout/NavBar.tsx` — barre de navigation (lien marque, inventaires, profil, déconnexion)
- `src/pages/DashboardPage.tsx` — liste des inventaires, invitations reçues, création d'inventaire
- `src/pages/InventoryDetailPage.tsx` — page d'un inventaire : onglets Équipement/Réservations/Membres/Invitations
- `src/pages/LoginPage.tsx` — formulaire de connexion
- `src/pages/ProfilePage.tsx` — profil courant (nom, email, code utilisateur)
- `src/pages/RegisterPage.tsx` — formulaire d'inscription
- `src/pages/inventory/EquipmentTab.tsx` — onglet matériel : piles, statuts, ajout/suppression
- `src/pages/inventory/InvitationsTab.tsx` — onglet invitations : envoyer/révoquer
- `src/pages/inventory/MembersTab.tsx` — onglet membres : rôles, transfert de propriété
- `src/pages/inventory/ReservationsTab.tsx` — onglet réservations : calendrier, création, annulation, note

</details>

<details>
<summary><strong>worker/</strong> — service Node.js/TypeScript autonome, envoie les rappels par e-mail selon une planification cron</summary>

- `.dockerignore` — fichiers exclus du contexte de build Docker
- `.env.example` — modèle de variables d'environnement (SMTP, clé API interne, planification)
- `.gitignore` — exclusions spécifiques au worker
- `Dockerfile` — image multi-étage (build TypeScript → runtime Node minimal)
- `package.json` / `package-lock.json` — dépendances npm (`node-cron`, `nodemailer`) et scripts
- `tsconfig.json` — configuration TypeScript (ESM/NodeNext)
- `tsconfig.test.json` — configuration TypeScript dédiée aux tests (inclut `src` + `test`)
- `vitest.config.ts` — configuration des tests (environnement Node)
- `src/apiClient.ts` — appels aux endpoints internes de l'API (réservations à venir, marquage « rappel envoyé »)
- `src/config.ts` — chargement et validation des variables d'environnement
- `src/index.ts` — point d'entrée : charge la config, crée le transport mail, démarre la planification
- `src/mailer.ts` — création du transport SMTP, construction et envoi de l'e-mail de rappel (échappement HTML anti-XSS)
- `src/reminderJob.ts` — orchestration d'une exécution : récupère les réservations à venir, envoie, marque comme traité
- `src/scheduler.ts` — planifie `reminderJob.ts` via `node-cron` selon `CRON_SCHEDULE`
- `test/apiClient.test.ts` — tests du client API interne
- `test/config.test.ts` — tests de validation de configuration
- `test/mailer.test.ts` — tests du mailer (contenu de l'e-mail, échappement HTML)
- `test/reminderJob.test.ts` — tests de l'orchestration du job de rappel
- `test/scheduler.test.ts` — tests de la planification cron

</details>

## Prérequis

- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (pour `docker compose up`,
  et pour les tests d'intégration de la suite de tests, basés sur Testcontainers)
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (pour compiler/tester en dehors de Docker)

## Démarrage rapide

```bash
cp .env.example .env
docker compose up --build
```

Cette commande construit l'image de l'API, démarre Postgres, attend que Postgres soit signalé
comme sain, applique les migrations EF Core et charge des données de démonstration au démarrage
(environnement de développement uniquement), puis expose l'API sur `http://localhost:8080`.
Vérifiez `GET http://localhost:8080/health` pour obtenir `{"status":"ok"}`.

## Identifiants de démonstration

Deux utilisateurs sont créés dans l'environnement de développement au premier démarrage :

| E-mail | Mot de passe |
|---|---|
| `alice@locaccessum.dev` | `Passw0rd!` |
| `bob@locaccessum.dev` | `Passw0rd!` |

## Lancer la suite de tests

```bash
cd backend
dotnet test
```

Docker doit être en cours d'exécution : la suite de tests d'intégration démarre une vraie
instance Postgres à chaque lancement via [Testcontainers](https://testcontainers.com/).

Les tests du frontend et du worker se lancent avec `npm test` dans leur dossier respectif.

**Intégration continue** : à chaque push et pull request sur `main`, GitHub Actions
([`.github/workflows/ci.yml`](.github/workflows/ci.yml)) compile et teste les trois composants
(backend avec Postgres via Testcontainers, frontend, worker).

## Protection anti-double-réservation

La réservation est protégée sur deux niveaux. Lorsqu'une demande de réservation arrive, le
service de réservation ouvre une transaction en base et prend un verrou avisoire Postgres
(`pg_advisory_xact_lock`) basé sur l'identité du stack de matériel (inventaire + nom +
référence), ce qui sérialise les tentatives de réservation concurrentes sur le même stack afin
qu'une seule requête à la fois évalue quelle unité est libre. En filet de sécurité au niveau de
la base — au cas où cette sérialisation serait un jour contournée — une contrainte d'exclusion
GiST sur la table des réservations rejette d'office toute réservation confirmée qui chevauche
une autre sur la même unité de matériel (erreur Postgres `23P01`), que le service de réservation
intercepte et retraduit en "stack complet" plutôt que de laisser remonter une erreur de base de
données.

## Configuration

Variables d'environnement (voir `.env.example`) :

| Variable | Rôle |
|---|---|
| `POSTGRES_USER` / `POSTGRES_PASSWORD` / `POSTGRES_DB` | Identifiants/base du conteneur Postgres |
| `ConnectionStrings__Default` | Chaîne de connexion EF Core (utilisée en dehors de Docker) |
| `Jwt__Issuer` / `Jwt__Audience` / `Jwt__Secret` / `Jwt__LifetimeHours` | Paramètres JWT (durée de vie 8h, pas de rafraîchissement) |
| `InternalApiKey` | Clé d'API pour les endpoints internes du worker de rappels |
| `Cors__FrontOrigin` | Origine CORS autorisée pour le (futur) frontend, par défaut `http://localhost:5173` |
| `SMTP_HOST` | Serveur SMTP pour l'envoi des rappels par e-mail (Mailtrap sandbox par défaut) |
| `SMTP_PORT` | Port du serveur SMTP |
| `SMTP_USER` | Identifiant SMTP (optionnel — vide désactive l'authentification SMTP) |
| `SMTP_PASS` | Mot de passe SMTP (optionnel, utilisé avec `SMTP_USER`) |
| `MAIL_FROM` | Adresse d'expéditeur des e-mails de rappel |
| `REMINDER_WINDOW_HOURS` | Fenêtre (en heures) avant le début d'une réservation pour déclencher le rappel, 24 par défaut |
| `CRON_SCHEDULE` | Expression cron de la planification d'exécution du worker, toutes les heures par défaut |

> ⚠️ **Avant un déploiement réel** (même une démo publique) : `Jwt__Secret` et `InternalApiKey`
> doivent être remplacés par des valeurs aléatoires fortes (ex. `openssl rand -hex 32`) dans le
> `.env` de cet environnement. Les valeurs du `.env.example` sont des placeholders volontairement
> publics — tant que l'app ne tourne qu'en local (`localhost`), ça ne présente aucun risque, mais
> un attaquant qui connaît ces valeurs peut forger un token JWT valide pour n'importe quel compte
> sans connaître son mot de passe. Ne pas modifier `.env.example` lui-même : il doit rester avec
> des valeurs factices pour documenter la configuration attendue.

## Worker de rappels

Le worker de rappels (`worker/`) est un service Node.js/TypeScript qui tourne indépendamment de
l'API. Selon une planification horaire (configurable), il interroge l'API pour les réservations
qui commencent dans la fenêtre à venir (24h par défaut) et envoie un e-mail de rappel à
l'utilisateur concerné, puis marque la réservation comme « rappel envoyé » pour ne pas la
renvoyer. Si un envoi échoue, le worker le journalise et continue sans marquer la réservation,
qui sera automatiquement retentée au passage suivant.

Pour le lancer seul, en dehors de `docker compose up` :

```bash
cd worker
cp .env.example .env
npm install
npm run build && npm start
```

Avec `docker compose up`, c'est `docker-compose.yml` qui injecte des variables nommées dans le
conteneur du worker : la plupart proviennent du `.env` racine (`SMTP_HOST`, `SMTP_PORT`,
`SMTP_USER`, `SMTP_PASS`, `MAIL_FROM`, `REMINDER_WINDOW_HOURS`, `CRON_SCHEDULE`), `API_BASE_URL`
est fixé en dur à `http://api:8080`, et `INTERNAL_API_KEY` est défini à partir de la valeur
`InternalApiKey` du `.env` racine (le même secret partagé que lit l'API).

Point important : `INTERNAL_API_KEY` (worker) doit être **identique** à `InternalApiKey` (API
backend), sinon les appels du worker vers l'API échoueront avec une erreur d'authentification.

Par défaut, le SMTP pointe vers un bac à sable Mailtrap (`sandbox.smtp.mailtrap.io`) — aucun
e-mail réel n'est envoyé aux utilisateurs pendant le développement ; les e-mails sont capturés par
Mailtrap pour inspection.

## Frontend

Le frontend (`frontend/`) est une application monopage (SPA) Vite + React + TypeScript qui
consomme l'API backend. Elle permet de s'inscrire, se connecter, créer et rejoindre des
inventaires, gérer le matériel (avec regroupement automatique des unités identiques en piles),
réserver des unités, consulter et annuler ses réservations, gérer les membres et les invitations
d'un inventaire.

Pour la lancer seule, en dehors de `docker compose up`, contre un backend qui tourne déjà :

```bash
cd frontend
cp .env.example .env
npm install
npm run dev
```

L'application est alors disponible sur `http://localhost:5173`.

Avec `docker compose up`, le frontend est construit dans une image Docker multi-étage (build
Vite puis service statique via `nginx:alpine`) et exposé sur le port `5173`. L'URL de l'API
(`VITE_API_BASE_URL`) est figée au moment de la construction de l'image — c'est le modèle de Vite
pour les variables d'environnement statiques — à `http://localhost:8080`, c'est-à-dire l'adresse
vue par le navigateur de l'utilisateur, pas l'adresse interne au réseau Docker utilisée par le
worker.

Le frontend reste volontairement simple côté logique (pas d'animations complexes, pas de gestion
d'état globale au-delà du contexte d'authentification), avec une identité visuelle un peu plus
soignée : vert pin sur fond papier chaud, IBM Plex Sans/Mono (les codes et références en
police mono), listes en lignes de registre plutôt qu'en cartes.

### Captures d'écran

| Inscription | Tableau de bord |
|---|---|
| ![Écran d'inscription](docs/screenshots/01-register.png) | ![Tableau de bord avec un inventaire](docs/screenshots/02-dashboard.png) |

| Équipement (avec stacking) | Réservations |
|---|---|
| ![Onglet Équipement, une pile dépliée montrant deux unités identiques](docs/screenshots/04-equipment-stack-expanded.png) | ![Onglet Réservations avec une réservation active](docs/screenshots/05-reservations.png) |

| Membres |
|---|
| ![Onglet Membres avec le propriétaire de l'inventaire](docs/screenshots/06-members.png) |

---

<!-- English version below -->

# Locaccessum

[![Release](https://img.shields.io/github/v/release/GONZALEZeDev/LocaccessumApp)](https://github.com/GONZALEZeDev/LocaccessumApp/releases/latest)

Shared-equipment inventory and booking system: register, join an inventory, and reserve
equipment stacks without double-booking.

> ⚠️ **This is an early version, a draft still under active development.** All three components
> (backend, worker, frontend) work end to end, but the project isn't finished — the UI stays
> intentionally minimal, and production hardening (secret rotation, TLS, etc.) hasn't been done
> yet.

This repository contains **the backend, the reminder worker, and the frontend** — a .NET Web API
and its data layer, a Node.js service that sends e-mail reminders, and a React/TypeScript web
app.

## Project structure

Every file git tracks, grouped by component.

<details>
<summary><strong>Root</strong> — configuration shared by all 3 components</summary>

- `.dockerignore` — files excluded from the Docker build context (API image)
- `.editorconfig` — shared style rules (indentation, LF line endings, file-scoped namespaces in C#)
- `.env.example` — template environment variables for `docker compose up` (deliberate placeholders, never real secrets)
- `.gitattributes` — forces LF line endings for every text file, regardless of OS
- `.gitignore` — untracked files/directories (build output, `node_modules`, real `.env` files, tooling scratch)
- `.github/workflows/ci.yml` — GitHub Actions pipeline: builds and tests all 3 components on every push/PR to `main`
- `Directory.Build.props` — MSBuild properties shared by every .NET project (targets `net10.0`, nullable enabled, warnings as errors)
- `README.md` — this file
- `docker-compose.yml` — orchestrates the 4 services (`postgres`, `api`, `worker`, `frontend`)
- `docker-compose.override.yml` — exposes the Postgres port (5432) locally; not loaded in production
- `backend/Locaccessum.sln` — .NET solution grouping the 4 backend projects
- `backend/.config/dotnet-tools.json` — declares `dotnet-ef` as a local tool (migration generation)

</details>

<details>
<summary><strong>backend/Locaccessum.Api/</strong> — ASP.NET Core web project: HTTP only (controllers, contracts, middleware), delegates persistence to Infrastructure</summary>

- `Abstractions/ICurrentUser.cs` — interface: the authenticated user's identity (Id, Email) extracted from the JWT
- `Authorization/InternalApiKeyAuthHandler.cs` — the "Internal" auth scheme: checks the `X-Internal-Api-Key` header in constant time (anti-timing-attack)
- `Authorization/InventoryPolicies.cs` — names of the 3 role policies (Member/Admin/Owner)
- `Authorization/InventoryRoleHandler.cs` — resolves the caller's role on a given inventory and checks it meets the required floor
- `Authorization/InventoryRoleRequirement.cs` — minimum-role requirement carried by a policy
- `Common/ApiProblem.cs` — builds `application/problem+json` error responses with a machine-readable code
- `Common/CurrentUser.cs` — `ICurrentUser` implementation, reads JWT claims
- `Common/SecurityHeadersMiddleware.cs` — adds security headers (CSP, X-Frame-Options, etc.) to every response
- `Common/TextSanitizer.cs` — strips HTML tags from free-text fields before storage (defense-in-depth against XSS)
- `Contracts/Auth/AuthResponse.cs` — login/register response (token + profile)
- `Contracts/Auth/LoginRequest.cs` — login payload
- `Contracts/Auth/RegisterRequest.cs` — registration payload
- `Contracts/Equipment/CreateEquipmentRequest.cs` — payload to create an equipment unit
- `Contracts/Equipment/EquipmentResponse.cs` — an equipment unit's representation
- `Contracts/Equipment/EquipmentStackResponse.cs` — grouped view of a stack of identical units (name + reference)
- `Contracts/Equipment/UpdateEquipmentRequest.cs` — update payload (status, informations...)
- `Contracts/Inventories/CreateInventoryRequest.cs` — payload to create an inventory
- `Contracts/Inventories/InventoryListItemResponse.cs` — a row in the "my inventories" list
- `Contracts/Inventories/InventoryResponse.cs` — an inventory's detail
- `Contracts/Inventories/TransferOwnershipRequest.cs` — ownership-transfer payload
- `Contracts/Inventories/UpdateInventoryRequest.cs` — payload to update an inventory
- `Contracts/Invitations/CreateInvitationRequest.cs` — invitation payload (user code + role)
- `Contracts/Invitations/InvitationResponse.cs` — an invitation's representation
- `Contracts/Members/MemberResponse.cs` — an inventory member's representation
- `Contracts/Members/UpdateMemberRoleRequest.cs` — role-change payload
- `Contracts/Reservations/CreateReservationRequest.cs` — reservation payload (by equipment or by name+reference stack match, optional note)
- `Contracts/Reservations/ReservationResponse.cs` — a reservation's representation
- `Contracts/Reservations/UpcomingReservationResponse.cs` — the view the worker consumes (reservations due for a reminder)
- `Contracts/Reservations/UpdateReservationNoteRequest.cs` — payload to edit a reservation's note
- `Contracts/Users/UserResponse.cs` — full profile (self)
- `Contracts/Users/UserSummaryResponse.cs` — minimal public profile (lookup by code)
- `Controllers/AuthController.cs` — `POST /api/auth/register`, `/login`
- `Controllers/EquipmentController.cs` — equipment CRUD, grouped-by-stack view
- `Controllers/InternalReservationsController.cs` — internal endpoints the worker consumes (API key, no JWT)
- `Controllers/InventoriesController.cs` — inventory CRUD, ownership transfer
- `Controllers/InvitationsController.cs` — create/list/accept/decline/revoke an invitation
- `Controllers/MembersController.cs` — list members, change a role, remove a member
- `Controllers/ReservationsController.cs` — calendar, creation, cancellation, a reservation's note
- `Controllers/UsersController.cs` — current profile (`/me`), lookup by user code
- `Dockerfile` — multi-stage image (SDK build → ASP.NET runtime), exposed on port 8080
- `Locaccessum.Api.csproj` — the web project's dependencies (JWT Bearer, Npgsql, EF Core Design)
- `Program.cs` — entry point: DI, authentication, CORS, rate limiting, HTTP pipeline
- `Properties/launchSettings.json` — local launch profiles (`dotnet run`)
- `Services/ReservationBookingService.cs` — booking business logic (Postgres advisory lock + exclusion constraint against double-booking)
- `appsettings.Development.json` — extra config for the Development environment
- `appsettings.json` — base config (logging, allowed hosts)

</details>

<details>
<summary><strong>backend/Locaccessum.Domain/</strong> — pure business entities and enums, no external dependency</summary>

- `Entities/Equipment.cs` — one physical unit of equipment (name, reference, status)
- `Entities/Inventory.cs` — an inventory shared by a team
- `Entities/Invitation.cs` — an invitation to join an inventory
- `Entities/Membership.cs` — a user's membership in an inventory, with their role
- `Entities/Reservation.cs` — a booking of an equipment unit over a time range, with an optional note
- `Entities/User.cs` — a user account
- `Enums/EquipmentStatus.cs` — `Active` / `Maintenance` / `Retired`
- `Enums/InvitationStatus.cs` — `Pending` / `Accepted` / `Declined` / `Revoked`
- `Enums/MembershipRole.cs` — `Owner` / `Admin` / `Member`
- `Enums/ReservationStatus.cs` — `Confirmed` / `Cancelled`
- `Locaccessum.Domain.csproj` — project with no NuGet dependencies

</details>

<details>
<summary><strong>backend/Locaccessum.Infrastructure/</strong> — data access (EF Core/PostgreSQL) and technical services (JWT, password hashing)</summary>

- `Auth/IJwtTokenService.cs` — interface: issue a JWT for a user
- `Auth/IPasswordHasher.cs` — interface: hash/verify a password
- `Auth/JwtOptions.cs` — related options (issuer, audience, secret, lifetime)
- `Auth/JwtTokenService.cs` — implementation (HMAC-SHA256, `sub`/`email` claims)
- `Auth/PasswordHasher.cs` — implementation (PBKDF2 via ASP.NET Core Identity)
- `Identity/IUserCodeGenerator.cs` — interface: generate a unique user code (`LOCA-XXXXXX`)
- `Identity/UserCodeGenerator.cs` — implementation (alphabet without ambiguous characters, cryptographic draw)
- `InfrastructureServiceCollectionExtensions.cs` — the DI registration point for the whole layer (DbContext, JWT, hasher...)
- `Locaccessum.Infrastructure.csproj` — dependencies (EF Core, Npgsql, EF Core Design)
- `Persistence/Configurations/EquipmentConfiguration.cs` — EF mapping for `Equipment`
- `Persistence/Configurations/InventoryConfiguration.cs` — EF mapping for `Inventory`
- `Persistence/Configurations/InvitationConfiguration.cs` — EF mapping for `Invitation` (unique index on a pending invitation)
- `Persistence/Configurations/MembershipConfiguration.cs` — EF mapping for `Membership`
- `Persistence/Configurations/ReservationConfiguration.cs` — EF mapping for `Reservation` (GiST exclusion constraint against overlap)
- `Persistence/Configurations/UserConfiguration.cs` — EF mapping for `User` (unique index on email/code)
- `Persistence/DbSeeder.cs` — demo dataset (alice/bob, the "Atelier Démo" inventory), Development only
- `Persistence/DesignTimeDbContextFactory.cs` — lets `dotnet ef` construct the `DbContext` without starting the host
- `Persistence/LocaccessumDbContext.cs` — the EF Core `DbContext`, registers every `DbSet`
- `Persistence/Migrations/20260908003150_InitialCreate.cs` (+ `.Designer.cs`) — initial schema
- `Persistence/Migrations/20261027150637_AddReservationNote.cs` (+ `.Designer.cs`) — adds the `note` column on reservations
- `Persistence/Migrations/LocaccessumDbContextModelSnapshot.cs` — snapshot of the current model (generated, the baseline for future migrations)

</details>

<details>
<summary><strong>backend/Locaccessum.Tests/</strong> — xUnit + FluentAssertions suite, integration tests against a real PostgreSQL via Testcontainers</summary>

- `Api/EquipmentStackTests.cs` — grouping by stack (name+reference) and per-status counts
- `Api/EquipmentTests.cs` — equipment CRUD, permissions, HTML sanitization on the informations field
- `Api/HealthTests.cs` — the `/health` endpoint
- `Api/InternalReservationsTests.cs` — internal endpoints the worker consumes (API key)
- `Api/InventoriesTests.cs` — inventory CRUD, role-based permissions
- `Api/InventorySettingsTests.cs` — editing an inventory's settings
- `Api/InvitationsTests.cs` — an invitation's full lifecycle
- `Api/LoginTests.cs` — login, invalid credentials, rate limiting
- `Api/MembersTests.cs` — managing members and their roles
- `Api/RegisterTests.cs` — registration, duplicate email, validation, rate limiting
- `Api/ReservationBookingTests.cs` — booking logic (by equipment, by stack, stack full)
- `Api/ReservationCalendarTests.cs` — the calendar endpoint (date range, equipment filter)
- `Api/ReservationCancelTests.cs` — cancelling a reservation and permissions
- `Api/ReservationConcurrencyTests.cs` — concurrent bookings on the same stack (anti-double-booking)
- `Api/ReservationNoteTests.cs` — reservation note: creation, editing, permissions, length cap
- `Api/SecurityHeadersTests.cs` — security headers present on responses
- `Api/UserSearchTests.cs` — user lookup by code
- `Api/UsersMeTests.cs` — the current profile, including a valid token for a since-deleted user
- `Auth/JwtTokenServiceTests.cs` — JWT issuing/validation
- `Auth/PasswordHasherTests.cs` — password hashing/verification
- `Auth/UserCodeGeneratorTests.cs` — user code generation and uniqueness
- `Domain/ReservationOverlapTests.cs` — the pure time-range overlap logic
- `Infrastructure/ApiFactory.cs` — the test `WebApplicationFactory`, pointed at the shared Postgres, resettable between tests
- `Infrastructure/DatabaseCollection.cs` — the xUnit collection sharing one Postgres container across every test class
- `Infrastructure/IntegrationTest.cs` — base class for integration tests (HTTP client, register/login helpers)
- `Infrastructure/PostgresFixture.cs` — starts the Postgres container (Testcontainers) and applies migrations
- `Infrastructure/TestDataFactory.cs` — low-level helpers (register, create an inventory) driving the real API
- `Locaccessum.Tests.csproj` — test dependencies (xUnit, FluentAssertions, Testcontainers, Respawn)
- `Persistence/SchemaTests.cs` — database-level constraints and indexes
- `Persistence/SeederTests.cs` — the demo dataset's consistency

</details>

<details>
<summary><strong>docs/screenshots/</strong> — screenshots used in this README</summary>

- `01-register.png`, `02-dashboard.png`, `04-equipment-stack-expanded.png`, `05-reservations.png`, `06-members.png`

</details>

<details>
<summary><strong>frontend/</strong> — React 19 / TypeScript app (Vite), Tailwind CSS v4 theme</summary>

- `.dockerignore` — files excluded from the Docker build context
- `.env.example` — template environment variable (the API's URL)
- `.gitignore` — frontend-specific exclusions
- `Dockerfile` — multi-stage image (Vite build → static nginx), exposes port 80
- `index.html` — HTML entry point, loads the IBM Plex Sans/Mono fonts
- `nginx.conf` — nginx config: SPA fallback + security headers
- `package.json` / `package-lock.json` — npm dependencies and scripts (`dev`/`build`/`test`)
- `tsconfig.json` — the app's TypeScript config (references `tsconfig.node.json`)
- `tsconfig.node.json` — TypeScript config for the config files themselves (`vite.config.ts`, `vitest.config.ts`)
- `vite.config.ts` — Vite config (React plugin, Tailwind, port 5173)
- `vitest.config.ts` — test config (jsdom environment, setup file)
- `vitest.setup.ts` — cleans up the DOM after each test (Testing Library)
- `src/App.tsx` — route declarations (public/protected) and the layout
- `src/main.tsx` — React entry point, mounts `<App />` into `#root`
- `src/index.css` — the Tailwind theme (pine/amber/canvas palette), fonts, global styles
- `src/vite-env.d.ts` — global Vite types (`import.meta.env`)
- `src/api/auth.ts` — `register`/`login` calls
- `src/api/client.ts` — the central HTTP client: token handling, errors, global 401 notification
- `src/api/client.test.ts` — tests for the HTTP client
- `src/api/equipment.ts` — equipment CRUD calls
- `src/api/inventories.ts` — inventory CRUD calls, ownership transfer
- `src/api/invitations.ts` — invitation-related calls
- `src/api/members.ts` — member-related calls
- `src/api/reservations.ts` — calendar/book/cancel/note calls
- `src/api/users.ts` — current-profile and lookup-by-code calls
- `src/auth/AuthContext.tsx` — React context: current user, login/register/logout, listens for global 401s
- `src/auth/AuthContext.test.tsx` — tests for the auth context
- `src/auth/ProtectedRoute.tsx` — route guard: redirects to `/login` when signed out
- `src/auth/PublicOnlyRoute.tsx` — route guard: redirects to `/` when already signed in
- `src/components/forms/Button.tsx` — button (primary/secondary/danger variants)
- `src/components/forms/ErrorText.tsx` — renders a form error message
- `src/components/forms/TextField.tsx` — a labeled input field
- `src/components/layout/AppLayout.tsx` — shared layout for protected pages (nav bar + content)
- `src/components/layout/NavBar.tsx` — the nav bar (brand link, inventories, profile, sign out)
- `src/pages/DashboardPage.tsx` — inventory list, received invitations, create-inventory form
- `src/pages/InventoryDetailPage.tsx` — an inventory's page: Equipment/Reservations/Members/Invitations tabs
- `src/pages/LoginPage.tsx` — the login form
- `src/pages/ProfilePage.tsx` — current profile (name, email, user code)
- `src/pages/RegisterPage.tsx` — the registration form
- `src/pages/inventory/EquipmentTab.tsx` — equipment tab: stacks, statuses, add/remove
- `src/pages/inventory/InvitationsTab.tsx` — invitations tab: send/revoke
- `src/pages/inventory/MembersTab.tsx` — members tab: roles, ownership transfer
- `src/pages/inventory/ReservationsTab.tsx` — reservations tab: calendar, booking, cancellation, note

</details>

<details>
<summary><strong>worker/</strong> — standalone Node.js/TypeScript service, sends e-mail reminders on a cron schedule</summary>

- `.dockerignore` — files excluded from the Docker build context
- `.env.example` — template environment variables (SMTP, internal API key, schedule)
- `.gitignore` — worker-specific exclusions
- `Dockerfile` — multi-stage image (TypeScript build → minimal Node runtime)
- `package.json` / `package-lock.json` — npm dependencies (`node-cron`, `nodemailer`) and scripts
- `tsconfig.json` — TypeScript config (ESM/NodeNext)
- `tsconfig.test.json` — TypeScript config dedicated to tests (includes `src` + `test`)
- `vitest.config.ts` — test config (Node environment)
- `src/apiClient.ts` — calls to the API's internal endpoints (upcoming reservations, marking "reminder sent")
- `src/config.ts` — loading and validating environment variables
- `src/index.ts` — entry point: loads config, creates the mail transport, starts the schedule
- `src/mailer.ts` — builds the SMTP transport, composes and sends the reminder e-mail (HTML-escaped against XSS)
- `src/reminderJob.ts` — orchestrates one run: fetches upcoming reservations, sends, marks as processed
- `src/scheduler.ts` — schedules `reminderJob.ts` via `node-cron` per `CRON_SCHEDULE`
- `test/apiClient.test.ts` — tests for the internal API client
- `test/config.test.ts` — tests for config validation
- `test/mailer.test.ts` — tests for the mailer (e-mail content, HTML escaping)
- `test/reminderJob.test.ts` — tests for the reminder job's orchestration
- `test/scheduler.test.ts` — tests for the cron scheduling

</details>

## Prerequisites

- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (for `docker compose up`, and for
  the test suite's Testcontainers-based integration tests)
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (for building/testing outside of Docker)

## Quick start

```bash
cp .env.example .env
docker compose up --build
```

This builds the API image, starts Postgres, waits for Postgres to report healthy, applies EF Core
migrations and seeds demo data on startup (development environment only), and exposes the API on
`http://localhost:8080`. Check `GET http://localhost:8080/health` for `{"status":"ok"}`.

## Seeded demo credentials

Two users are seeded in the Development environment on first run:

| Email | Password |
|---|---|
| `alice@locaccessum.dev` | `Passw0rd!` |
| `bob@locaccessum.dev` | `Passw0rd!` |

## Running the test suite

```bash
cd backend
dotnet test
```

Docker must be running: the integration test suite spins up a real Postgres instance per test run
via [Testcontainers](https://testcontainers.com/).

Frontend and worker tests run with `npm test` in their respective folders.

**Continuous integration**: on every push and pull request to `main`, GitHub Actions
([`.github/workflows/ci.yml`](.github/workflows/ci.yml)) builds and tests all three components
(backend against Postgres via Testcontainers, frontend, worker).

## Anti-double-booking protection

Booking is protected in two layers. When a reservation request comes in, the booking service opens
a database transaction and takes a Postgres advisory lock (`pg_advisory_xact_lock`) keyed on the
equipment stack's identity (inventory + name + reference), which serializes concurrent booking
attempts against the same stack so only one request at a time evaluates which unit is free. As a
database-level backstop — in case that serialization is ever bypassed — a GiST exclusion constraint
on the reservations table rejects any overlapping, confirmed reservation for the same equipment unit
outright (Postgres error `23P01`), which the booking service catches and reports back as the stack
being full rather than surfacing a database error.

## Configuration

Environment variables (see `.env.example`):

| Variable | Purpose |
|---|---|
| `POSTGRES_USER` / `POSTGRES_PASSWORD` / `POSTGRES_DB` | Postgres container credentials/database |
| `ConnectionStrings__Default` | EF Core connection string (used when running the API outside Docker) |
| `Jwt__Issuer` / `Jwt__Audience` / `Jwt__Secret` / `Jwt__LifetimeHours` | JWT auth settings (8h lifetime, no refresh) |
| `InternalApiKey` | API key for the internal reminder-worker endpoints |
| `Cors__FrontOrigin` | Allowed CORS origin for the (future) frontend, default `http://localhost:5173` |
| `SMTP_HOST` | SMTP server for sending reminder e-mails (Mailtrap sandbox by default) |
| `SMTP_PORT` | SMTP server port |
| `SMTP_USER` | SMTP username (optional — empty disables SMTP authentication) |
| `SMTP_PASS` | SMTP password (optional, paired with `SMTP_USER`) |
| `MAIL_FROM` | Sender address for reminder e-mails |
| `REMINDER_WINDOW_HOURS` | Hours-ahead window before a reservation start to trigger the reminder, default 24 |
| `CRON_SCHEDULE` | Cron expression for the worker's run schedule, hourly by default |

> ⚠️ **Before any real deployment** (even a public demo): `Jwt__Secret` and `InternalApiKey` must
> be replaced with strong random values (e.g. `openssl rand -hex 32`) in that environment's `.env`.
> The `.env.example` values are deliberately public placeholders — as long as the app only runs
> locally (`localhost`), this is harmless, but anyone who knows these values can forge a valid JWT
> for any account without knowing its password. Don't edit `.env.example` itself: it should keep
> dummy values so it documents the expected configuration.

## Reminder worker

The reminder worker (`worker/`) is a standalone Node.js/TypeScript service. On an hourly schedule
(configurable), it polls the API for reservations starting within the upcoming window (24h by
default) and sends a reminder e-mail to the corresponding user, then marks the reservation as
"reminder sent" so it isn't resent. If a send fails, the worker logs it and moves on without
marking the reservation, which is retried automatically on the next run.

To run it standalone, outside of `docker compose up`:

```bash
cd worker
cp .env.example .env
npm install
npm run build && npm start
```

With `docker compose up`, `docker-compose.yml` injects specific named variables into the worker
container: most come from the root `.env` (`SMTP_HOST`, `SMTP_PORT`, `SMTP_USER`, `SMTP_PASS`,
`MAIL_FROM`, `REMINDER_WINDOW_HOURS`, `CRON_SCHEDULE`), `API_BASE_URL` is hardcoded to
`http://api:8080`, and `INTERNAL_API_KEY` is set from the root `.env`'s `InternalApiKey` value
(the same shared secret the API reads).

Important: `INTERNAL_API_KEY` (worker) must **match** `InternalApiKey` (backend API) exactly, or
the worker's calls to the API will fail authentication.

By default, SMTP points at a Mailtrap sandbox (`sandbox.smtp.mailtrap.io`) — no real e-mails are
sent to users during development; e-mails are captured by Mailtrap for inspection.

## Frontend

The frontend (`frontend/`) is a Vite + React + TypeScript single-page app that consumes the
backend API. It supports registering, logging in, creating and joining inventories, managing
equipment (with automatic stacking of identical units), reserving units, viewing and cancelling
reservations, and managing an inventory's members and invitations.

To run it standalone, outside of `docker compose up`, against an already-running backend:

```bash
cd frontend
cp .env.example .env
npm install
npm run dev
```

The app is then available at `http://localhost:5173`.

With `docker compose up`, the frontend is built as a multi-stage Docker image (a Vite build,
then served statically via `nginx:alpine`) and exposed on port `5173`. The API URL
(`VITE_API_BASE_URL`) is baked in at image build time — per Vite's static-env-var model — as
`http://localhost:8080`, i.e. the address as seen by the user's browser, not the Docker-network-
internal address the worker uses.

The frontend stays intentionally simple on the logic side (no complex animations, no global state
management beyond the auth context), with a slightly more considered visual identity: pine green
on a warm paper background, IBM Plex Sans/Mono (codes and references in the mono face), and
ledger-style bordered rows instead of card grids.

### Screenshots

| Register | Dashboard |
|---|---|
| ![Registration screen](docs/screenshots/01-register.png) | ![Dashboard with one inventory](docs/screenshots/02-dashboard.png) |

| Equipment (with stacking) | Reservations |
|---|---|
| ![Equipment tab, one stack expanded showing two identical units](docs/screenshots/04-equipment-stack-expanded.png) | ![Reservations tab with an active reservation](docs/screenshots/05-reservations.png) |

| Members |
|---|
| ![Members tab with the inventory's owner](docs/screenshots/06-members.png) |
