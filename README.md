# MyWidgets · PC de dev

Une carte de bureau pour Windows 11 x64 regroupe les quotas de Claude Code et Codex, les ressources du PC et deux actions sur les ports TCP. Widget Canvas affiche la carte. MyWidgets collecte les mesures et place la barre de saisie en bas de la fenêtre.

![PC de dev avec les quotas Claude Code et Codex, les jauges du PC et les commandes de port](docs/images/pc-de-dev.png)

## Installer et démarrer

Utilise PowerShell 7, le SDK .NET 11 et les sessions locales de Claude Code et Codex. Vérifie que les deux CLI sont connectées avec ton compte Windows. Dans le dossier du dépôt, lance cette commande.

```powershell
pwsh -NoProfile -File .\Install.ps1
```

Le script télécharge Widget Canvas et cloudflared, vérifie leurs empreintes SHA-256 et leurs signatures, puis compile et teste MyWidgets. Il installe Widget Canvas si nécessaire, inscrit la carte « PC de dev » et crée un raccourci dans le dossier Démarrage de Windows. Il remplace les deux anciennes cartes du prototype si elles sont présentes.

Le raccourci pointe vers le dossier de compilation. Relance le script après avoir déplacé le dépôt. Le projet utilise WidgetCore, une bibliothèque interne au paquet Widget Canvas. Vérifie la compatibilité avant de modifier la version épinglée dans le script.

## Affichage et veille

- **IA** replie ou affiche les quotas de Claude Code et Codex. **PC** fait de même pour les disques et les jauges matérielles. Les deux sections se replient indépendamment. La carte adapte sa hauteur et mémorise le choix dans `%LOCALAPPDATA%\MyWidgets\sections.txt`. Les commandes de port restent accessibles.
- **Éveil** suspend la veille automatique du PC. Choisis 15 min, 30 min, 1 h, 2 h, 4 h ou **Autre durée…** pour saisir de 1 à 10 080 minutes. Le bouton affiche le temps restant. **Sans limite** affiche ∞.
- Pour mettre fin à la demande, clique sur le temps restant ou sur ∞ puis choisis **Arrêter le maintien en éveil**. La demande prend aussi fin à la fermeture de MyWidgets. Au démarrage, elle est désactivée.

L’écran peut s’éteindre et la session peut se verrouiller. La commande de mise en veille manuelle reste disponible.

## Lire les mesures

| Indicateur | Lecture | Actualisation |
| --- | --- | --- |
| Claude Code et Codex | Quota restant sur 5 h et 7 jours, délai et date du prochain renouvellement en heure locale | 5 min |
| C: et D: | Espace libre en Go et part libre de chaque disque | 15 s |
| RAM et CPU | Mémoire physique utilisée et charge du processeur | 15 s |
| Intel et NVIDIA | Charge du moteur le plus sollicité de chaque GPU | 15 s |

Sous 15 % de quota restant, l’anneau devient rouge et affiche un point d’exclamation. Un tiret indique une mesure absente. Certaines sessions Codex fournissent uniquement la fenêtre hebdomadaire. En cas de session expirée, reconnecte la CLI concernée. Si MyWidgets s’arrête, la dernière image reste visible. Vérifie les heures de collecte en bas de la carte.

Le collecteur associe les compteurs Windows aux GPU via leur identifiant DXGI et additionne les charges des processus pour chaque moteur. La fenêtre utilise 80 % d’opacité. La barre suit la carte et reste masquée dans Alt+Tab.

## Gérer un port TCP

Saisis un port entre 1 et 65535. Les deux actions demandent confirmation avec le nom du processus et son PID.

- **Carré rouge** — force l’arrêt du processus. Cela ferme aussi ses autres connexions et peut faire perdre des travaux non enregistrés.
- **Chaîne bleue** — ouvre un tunnel HTTPS public Cloudflare vers le service HTTP local. Le widget vérifie la réponse publique avant de copier le lien dans le presse-papiers. Le service reçoit l’en-tête HTTP Host correspondant à localhost et au port saisi.
- **Croix** — ferme le tunnel actif. Son infobulle indique le port partagé. Ferme le tunnel avant de partager un autre port.

Toute personne qui possède le lien peut atteindre le service. Le lien peut apparaître dans l’historique du presse-papiers. MyWidgets surveille le processus local et le port. Windows arrête le client cloudflared associé quand MyWidgets se ferme.

## Sessions et confidentialité

MyWidgets interroge Codex par son canal local et lit la session de Claude Code pour demander les quotas à Anthropic. Les CLI gèrent les connexions. La source d’usage de Claude est interne et peut évoluer.

Les relevés sont intégrés à une image dans la bibliothèque locale de Widget Canvas. Le fichier `quotas.widgetcanvas` contient un instantané à l’installation. Il est inutile de l’importer une seconde fois. Les mises à jour suivantes passent directement par la bibliothèque locale.

Les exports de cartes, les fichiers de session, les outils téléchargés et les résultats de compilation sont exclus de Git. Les logos Claude et Codex proviennent de [Lobe Icons](https://github.com/lobehub/lobe-icons).

## Tester

Après installation, exécute les contrôles de calcul et de rendu hors ligne.

```powershell
dotnet bin/Release/net11.0-windows/MyWidgets.dll --test
```

Pour vérifier la saisie sur le bureau, laisse le champ Port vide et le widget visible. Le test déplace temporairement la souris, saisit un numéro, attend un rafraîchissement, réduit la fenêtre et la restaure. Laisse le clavier libre pendant le test.

```powershell
.\Test-PortBar.ps1
```

## Arrêter et désinstaller

Ferme le tunnel actif, puis arrête MyWidgets dans le Gestionnaire des tâches. Retire le raccourci MyWidgets dans `shell:startup` pour désactiver le lancement automatique. Supprime la carte depuis Widget Canvas.
