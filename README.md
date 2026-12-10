# ForecastBench

Banc d'essai pour mesurer la précision d'un outil de prévision comptable (ici **Athena**) selon deux axes :

- le **nombre d'années fiscales vues** avant de prévoir ;
- la **taille de l'amorce** : le nombre de premiers mois de l'année cible qu'on révèle à l'outil avant de lui demander la suite.

Il fournit un indice de précision, un intervalle de confiance, des p-values, des graphiques, et confronte la
« fluency » d'Athena à l'erreur réellement mesurée.

## Le protocole

Validation *walk-forward* : à chaque point, l'outil ne voit **que** le passé.

```
Années vues          Amorce (m mois révélés de l'année cible)        Évalué sur
[A1]           → A2 :  ■■■□□□□□□□□□   (m = 3)                       les mois □ de A2
[A1 A2]        → A3 :  ■■■□□□□□□□□□                                 les mois □ de A3
[A1 A2 A3]     → A4 :  ■■■■■■□□□□□□   (m = 6)                       les mois □ de A4
...
```

Pour chaque point (années vues × amorce) et chaque prévisionniste configuré (Athena + des références simples) :

| Question | Réponse fournie |
|---|---|
| Quelle précision ? | Perte moyenne par compte, MAE, RMSE, WAPE, sMAPE sur les mois non révélés |
| Athena fait-elle mieux qu'une référence ? | **Skill score**, **IC bootstrap**, **p-values** (permutation + Wilcoxon), corrigées Holm |
| Voir une année de plus améliore-t-il la prévision ? | Tests appariés N → N+1 années et **tendance**, à amorce fixée |
| Révéler un mois de plus améliore-t-il la prévision ? | Tests appariés m → m' mois et **tendance**, à années vues fixées |
| La fluency d'Athena reflète-t-elle sa vraie précision ? | Corrélation de Spearman fluency ↔ erreur, avec p-value |

L'unité statistique est le **compte** (la ligne) : l'erreur d'un compte est divisée par sa taille habituelle
(montant absolu moyen), pour que les gros comptes n'écrasent pas les autres. Les tests sont appariés : un compte est
comparé à lui-même entre deux modèles, deux nombres d'années ou deux tailles d'amorce.

## Démarrage rapide (Fedora)

```bash
sudo dnf install dotnet-sdk-9.0
cp /chemin/vers/AthenaC2D.dll lib/            # la DLL n'est pas fournie dans le zip
dotnet test
dotnet run --project src/ForecastBench.Cli -- sample     # jeu fictif dans data/sample (pour essayer)
dotnet run --project src/ForecastBench.Cli -- run        # lit ./experiment.json
```

Pendant l'exécution, une barre de progression s'affiche sur la sortie d'erreur : étape en cours, avancement,
temps écoulé, temps restant estimé et calcul en cours (ex. `athena · 3 an(s) vu(s) → 2009 · amorce 6 mois`).
Elle reste animée pendant un long appel à Athena. Si la sortie d'erreur est redirigée
(`… run 2> progression.log`), une ligne est écrite tous les 10 % à la place. `"progress": false` la désactive.

Les résultats arrivent dans `results/<horodatage>/` :

- **`report.html`** : graphiques interactifs (à ouvrir dans un navigateur, fonctionne hors connexion) ;
- `report.md` : tableaux croisés années vues × amorce ;
- les CSV détaillés : `step_metrics`, `baseline_comparisons`, `learning_curves`, `account_losses`, `diagnostics`,
  `diagnostic_calibration` et `predictions` (avec une colonne `revealed`).

> Cible : **.NET 9** (C# 13). Pour passer à .NET 10, changez `TargetFramework` en `net10.0` dans
> `Directory.Build.props` : c'est le seul endroit concerné.

## Vos données

Un fichier CSV **par année fiscale** dans un même dossier ; l'ordre alphabétique des noms = l'ordre chronologique
(`FY2019.csv`, `FY2020.csv`…). Une ligne par compte (même compte à la même ligne dans tous les fichiers),
une colonne par mois fiscal. Tout se règle dans `experiment.json` → section `data` (séparateur, `fr-FR` pour `1 234,56`,
en-tête, colonnes à ignorer). Les comptes entièrement nuls sont exclus des tests.

## Données publiques : entreprises américaines (SEC)

La commande `import-sec` télécharge les comptes trimestriels publiés par des entreprises cotées américaines
(API XBRL « companyfacts » de la SEC : gratuite, sans clé) et les met au format du banc d'essai.

```bash
# 1. Mettez votre nom et votre adresse e-mail dans "userAgent" (exigence de la SEC, sinon HTTP 403)
nano import-sec.json
# 2. Téléchargez et assemblez (quelques minutes ; les réponses sont gardées dans data/raw/sec)
dotnet run --project src/ForecastBench.Cli -- import-sec
# 3. Lancez l'expérience sur l'un des jeux produits, sans modifier de configuration
dotnet run --project src/ForecastBench.Cli -- run --config experiment.sec.json --data data/sec/fenetres/toutes-2017-2022
```

- **Couverture** : l'API ne contient que les publications au format XBRL, obligatoire depuis 2009 (grandes entreprises)
  et 2011 (petites). Rien avant. Le compte de résultat 2008 des grandes entreprises se reconstitue toutefois grâce aux
  comparatifs publiés en 2009. La commande affiche une **carte de couverture** entreprise × exercice pour choisir ses fenêtres.
- **Trimestres** : 4 colonnes par exercice (T1..T4) au lieu de 12. Dans les rapports, « amorce 2 mois » se lit donc
  « 2 trimestres révélés » ; `experiment.sec.json` teste les amorces 1 à 3. Les entreprises publient surtout des cumuls
  (6 mois, 9 mois, année) : chaque trimestre est reconstitué par différence (T4 = année − 9 mois).
  Flux (compte de résultat, trésorerie) = montant du trimestre ; bilan = solde en fin de trimestre.
- **Exercice** : année de clôture, sauf clôture entre janvier et mars (exercice clos fin janvier 2020 = « 2019 », convention des distributeurs).
- **Jeux produits** (`data/sec`) :
  - `entreprises/<id>/` : une entreprise seule (peu de lignes, donc peu de puissance statistique) ;
  - `fenetres/<nom>/` : plusieurs entreprises sur une même période. Une entreprise n'entre dans une fenêtre que si elle
    a des comptes complets sur **toute** la fenêtre : pour garder une entreprise disparue, la fenêtre doit se terminer
    avant sa chute. C'est ce qui permet de ne pas étudier que des entreprises qui ont duré.
  - dans chaque dossier, `comptes.tsv` donne l'origine de chaque ligne (entreprise, taille, statut, concept XBRL utilisé).
- **Échantillon fourni** : 17 entreprises actives (8 grandes, 5 moyennes, 4 petites) et 13 faillites ou restructurations
  (Sears, J.C. Penney, Toys "R" Us, Rite Aid, Bed Bath & Beyond, Big Lots, Party City, Pier 1, RadioShack, Kodak,
  Stein Mart, Francesca's, Tuesday Morning), avec 23 comptes et 7 fenêtres autour des crises (2009, 2011, 2019, covid).
  Les faillites sont surtout des distributeurs : ajoutez d'autres secteurs dans `companies` (CIK sur
  https://www.sec.gov/search-filings, les entreprises disparues y figurent).
- `--offline true` réassemble à partir du cache, sans réseau (pour changer de fenêtres ou de comptes).
- `"revisions": "original"` (défaut) prend les premiers chiffres publiés : le T4 (année − 9 mois) est calculé sur des
  chiffres de la même époque. `"latest"` prend les chiffres retraités, mais mélange alors un total annuel retraité des
  années plus tard et des cumuls 9 mois d'origine : T4 faux en cas de retraitement (vu chez Procter & Gamble 2013,
  Lancaster 2012, Ford et Caterpillar 2013). Connu aussi : les trimestres de Rite Aid 2014–2016 sont mal découpés ;
  retirez Rite Aid en attendant une correction.

## Données publiques : Trésor américain (relevé mensuel)

La commande `import-treasury` télécharge le relevé mensuel du Trésor américain (Monthly Treasury Statement, API
« Fiscal Data », gratuite, sans clé) : une seule entité, des centaines de lignes, 12 mois par exercice.

```bash
dotnet run --project src/ForecastBench.Cli -- import-treasury
dotnet run --project src/ForecastBench.Cli -- run --config experiment.treasury.json --data data/treasury/mts-2017-2023-covid
```

- **Tables** : recettes par source (`mts_table_4`, préfixe `REC`) et dépenses par administration (`mts_table_5`, `DEP`).
  Montant du mois : le net, sinon le brut (certaines sous-lignes n'ont que le brut).
- **Exercice fédéral** : octobre → septembre (M1 = octobre, M12 = septembre). Le détail par ligne n'existe dans l'API
  que depuis mars 2015 : exercices 2016 → 2026, covid compris, ni 2008 ni 2011.
- **Lignes** : seules les lignes de détail (type `D`) sont gardées, pas les totaux ni les titres de section (pas de
  double compte). Les identifiants changent à chaque publication : une ligne est reconnue par le chemin de ses
  libellés (« Section › Sous-section › Ligne »). Une ligne créée, supprimée ou renommée en cours de fenêtre en est
  exclue (le bilan les compte) ; une ligne toujours nulle aussi ; un mois non publié pour une ligne présente vaut 0.
- **Fenêtres** fournies : `mts-2016-2026`, `mts-2016-2019-avant-covid`, `mts-2017-2023-covid`. Un exercice incomplet
  (moins de 12 mois publiés) écarte la fenêtre, avec un message.
- `--offline true` réassemble depuis le cache (`data/raw/treasury`).

## Athena

### Ce que fait l'adaptateur

Pour un point (N années vues, m mois révélés), `AthenaForecaster` :

1. apprend, **sur les N années seulement**, une normalisation par compte vers [-1 ; 1] ;
2. appelle `Athena.Initialize(année 1, 3, 8)`, puis `Learn(année 2)` … `Learn(année N)` ;
3. appelle `Test(amorce)` : les m premiers mois de l'année N+1 normalisés, **0 pour les mois à prévoir** ;
4. reconvertit l'`Echo` en montants ; transmet la `Fluency` (et la part de valeurs écrêtées) comme diagnostics.

Les vecteurs sont au format attendu : lignes du CSV concaténées (`index = compte × 12 + mois`).

### Réglages (`experiment.json` → forecaster `athena` → `parameters`)

| Paramètre | Défaut | Rôle |
|---|---|---|
| `initArgs` | `[3, 8]` | 2ᵉ et 3ᵉ arguments de `Athena.Initialize` |
| `scaling` | `zscore` | encodage : `zscore`, `tanh`, `max-abs` (niveaux) ou `yoy` (écart à l'an dernier), voir ci-dessous |
| `scaleFactor` | 3 / 2 / 1,2 / 3 | `zscore` et `tanh` : nombre d'écarts-types ramenés à ±1 ; `max-abs` : marge ; `yoy` : nombre d'écarts types de variation ramenés à ±1 |
| `isolateEachTest` | `true` | `true` : instance neuve pour chaque `Test` (sûr si `Test` modifie l'état d'Athena) ; `false` : une instance par nombre d'années, réutilisée pour toutes les amorces (plus rapide) |

**Pourquoi pas « centrée réduite » telle quelle ?** Une valeur centrée réduite n'est pas bornée : un mois à 2 écarts-types
vaut 2, hors de [-1 ; 1]. D'où les trois options :

- `zscore` (défaut) : centrée réduite puis divisée par `scaleFactor` (3) ; au-delà de ±3σ, la valeur est écrêtée.
  Le diagnostic `clipped-share` indique la part de valeurs écrêtées : si elle est élevée, augmentez `scaleFactor`.
- `tanh` : centrée réduite puis compressée par tanh ; jamais d'écrêtage brutal, mais les extrêmes sont tassés.
- `max-abs` : division par le maximum absolu du compte × marge ; **non centrée**.

Point d'attention : avec `zscore` et `tanh`, le **0** placé dans les mois à prévoir correspond à la **moyenne du compte**,
pas à un montant nul. Avec `max-abs`, 0 est un vrai zéro.

- `yoy` (écart à l'an dernier) : chaque année d'apprentissage est montrée comme sa **variation** par rapport à l'année
  précédente (même compte, même mois), divisée par `scaleFactor` × l'écart quadratique moyen de ces variations.
  L'amorce contient l'écart des mois révélés au même mois de la dernière année vue. Le 0 des mois à prévoir signifie
  donc « **comme l'an dernier** » : une case qu'Athena ne remplit pas retombe sur la référence naïve, et non sur la moyenne
  historique. Il faut deux années pour une variation : avec une seule année vue, la prévision reprend l'an dernier
  (Athena n'est pas interrogée, pas de diagnostic).

Pourquoi `yoy` : sur les données SEC, la prévision d'Athena en `zscore` vaut à peu près l'an dernier tiré de 42 % vers la
moyenne historique du compte. Ce retour vers la moyenne suit presque exactement la fluency (ρ = −0,96 : fluency basse
= cases non remplies = moyenne). Il donne une impression de pessimisme sur des comptes en croissance et aplatit la
saisonnalité. Pour comparer les deux encodages dans une même expérience, déclarez Athena deux fois avec des noms
différents (`"name": "athena-yoy"`), comme dans `experiment.sec.json`.

### Si la compilation échoue sur Athena

Tout le code qui touche la DLL tient dans `src/ForecastBench.Adapters.Athena/Engine/AthenaC2DEngine.cs`.
L'espace de noms supposé est `AthenaC2D` (ligne `using AthenaLibrary = AthenaC2D.Athena;`) : s'il est différent,
c'est cette ligne qu'il faut adapter. Même chose si `Echo` ou `Fluency` n'ont pas le type attendu (suite de nombres, nombre).

Sans `lib/AthenaC2D.dll`, la solution compile quand même (tests compris) : seul le prévisionniste `athena`
échouera avec un message explicite. Après avoir copié la DLL, relancez la compilation.

## Lire les résultats

- **Skill** = 1 − Σ perte(modèle) / Σ perte(référence). `+0,20` = 20 % d'erreur en moins que la référence ;
  négatif = moins bien. ▲/▼ (ou point plein dans les graphiques) = différence significative selon **tous** les tests,
  après correction des tests multiples.
- **Modèles de comparaison** (`forecasters[].type`) :

  | Type | Principe | Utilise l'amorce |
  |---|---|---|
  | `last-year` | même mois l'an dernier (référence par défaut) | non |
  | `last-year-adjusted` | dernière année + écart moyen observé pendant l'amorce | oui |
  | `ytd-ratio` | « atterrissage » des contrôleurs de gestion : N-1 × (cumul N / cumul N-1), ratio borné (`maxRatio`, défaut 4) | oui |
  | `mean-of-years` | moyenne mois par mois des années vues (`window` pour les N dernières) | non |
  | `linear-trend` | tendance linéaire par mois | non |
  | `ets` | **Holt-Winters** (ETS additif : niveau, tendance amortie, saisonnalité), paramètres ajustés compte par compte ; même famille que PREVISION.ETS d'Excel. `damped: false` pour une tendance non amortie | oui |
  | `shrink-to-mean` | **référence prudente** : an dernier + λ × (moyenne du compte − an dernier). λ est appris sur les années vues seulement (on rejoue « prévoir l'année y à partir des précédentes », grille 0 → 1) et figure dans les diagnostics (`lambda`). `target` : `account-mean` (moyenne de tous les mois, comme le 0 d'Athena en zscore) ou `period-mean` (moyenne du même mois). `lambda` : valeur fixe | non |

  `ets` est la référence « standard » à battre : c'est le modèle statistique le plus utilisé en prévision financière.
  Vous pouvez en faire la référence des comparaisons avec `"baseline": "ets"`.
  `shrink-to-mean` est la référence qui juge Athena : en `zscore`, ses prévisions ressemblent à « l'an dernier tiré vers
  la moyenne » (d'autant plus que la fluency est basse). Pour tester directement si Athena apporte plus que cette
  prudence, mettez `"baseline": "shrink-account"` (le nom déclaré dans `forecasters`).
- **Tendances** :
  - `loss` : perte brute. Elle mélange l'effet « j'en sais plus » et la difficulté propre à l'année ou aux mois évalués
    (avec une amorce plus longue, on évalue d'autres mois, et moins de mois).
  - `excess-loss` : perte du modèle − perte de la référence sur **les mêmes mois**. Elle neutralise en grande partie
    cette difficulté. **C'est le score à regarder pour juger de l'apprentissage**, sur les deux axes.
- **Diagnostics** : un indicateur de confiance utile est significativement corrélé à l'erreur. Si Athena considère
  qu'une fluency élevée = bonne prédiction, on attend ρ < 0 (fluency haute, erreur basse).

### Limites à garder en tête

- **Comptes corrélés** : en comptabilité, des comptes bougent ensemble. Les tests les supposent indépendants ; les
  p-values peuvent donc être un peu optimistes. Regardez aussi les IC et la cohérence d'un point à l'autre.
- **Tests multiples** : avec 5 années × 11 amorces, la correction de Holm (sur tous les points d'un prévisionniste) est
  exigeante. `"correction": "benjamini-hochberg"` est moins conservatrice.
- **Fluency** : un point = un appel à `Test`. Avec `isolateEachTest: false`, les appels partagent l'instance.
- **Monte-Carlo** : avec 10 000 permutations, la plus petite p-value possible est ≈ 1e-4.

## Architecture

Clean Architecture : les dépendances pointent **vers le centre**. Le cœur ne connaît ni CSV, ni console, ni Athena.

```
                 ┌──────────────────────────── Cli (composition root, experiment.json, catalogues)
                 │
     ┌───────────┴──────────┐         ┌────────── Adapters.Athena (Athena → IForecaster ; seul projet lié à la DLL)
     ▼                      │         ▼
 Infrastructure ────────────┼───► Application ───► Domain
 (CSV, références,          │     (ports, walk-forward,    (AmountMatrix, FiscalYear, FiscalHistory,
  rapports, HTML)           │      métriques, statistiques)  PartialYear = amorce sans fuite possible)
```

| Projet | Contenu | Dépend de |
|---|---|---|
| `Domain` | Modèle fiscal immuable ; `PartialYear` ne contient physiquement que les mois révélés | rien |
| `Application` | Ports `IForecaster` (requête = historique + amorce), `IFiscalDataSource`, `IExperimentReporter` ; walk-forward ; comparaisons, courbes, calibration des diagnostics ; tests statistiques. `Importing/` : exercices fiscaux, trimestres reconstitués à partir des cumuls, fenêtres multi-entreprises (ports `ICompanyFactsSource`, `IDatasetWriter`) | Domain |
| `Infrastructure` | Lecture et écriture CSV, références, rapports console/CSV/Markdown/HTML, générateur fictif ; `Importing/Sec/` : client de l'API SEC (cache, débit limité) | Application |
| `Adapters.Athena` | Normalisation, encodage des vecteurs, cycle Initialize/Learn/Test ; `Engine/AthenaC2DEngine.cs` seul contact avec la DLL | Application |
| `Cli` | Configuration, catalogues de composants, assemblage | tout |
| `Tests` | Tests xUnit (dont l'adaptateur Athena avec une fausse Athena en mémoire) | Infrastructure, Adapters.Athena |

### Faire évoluer : « je veux… → je touche… »

Chaque point d'extension est une interface + une ligne dans `src/ForecastBench.Cli/Composition/Catalogs.cs`.

| Je veux… | J'implémente… | Puis… |
|---|---|---|
| tester un nouveau modèle | `IForecaster` | `Forecasters()` |
| une autre normalisation pour Athena | `IValueScaler` | `ValueScalers.Create` |
| une nouvelle métrique (MASE, biais…) | `IAccuracyMetric` | `Metrics()` |
| un autre test, une autre correction | `ISignificanceTest`, `IMultipleTestingCorrection` | `SignificanceTests()`, `Corrections()` |
| un autre point de vue sur les courbes | `IAccountScore` | `LearningCurveScores()` |
| lire Excel, SQL, une API | `IFiscalDataSource` | `CompositionRoot` |
| importer une autre source publique (autre pays, autre API) | `ICompanyFactsSource` | `ImportComposition` |
| changer le format des jeux importés | `IDatasetWriter` | `ImportComposition`, `TreasuryComposition` |
| importer un autre état mensuel publié | `IMonthlyStatementSource` | `TreasuryComposition` |
| un autre format de sortie | `IExperimentReporter` | `Reporters()` |
| suivre l'avancement autrement (journal, notification…) | `IProgress<ExperimentProgress>` | `CommandLine.RunExperiment` |

Le gabarit du rapport HTML est un fichier à part (`Infrastructure/Reporting/Html/report-template.html`) : on peut
retoucher les graphiques sans toucher au C#.
