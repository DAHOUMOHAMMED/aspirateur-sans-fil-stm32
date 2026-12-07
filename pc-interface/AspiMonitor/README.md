# AspiMonitor – Interface PC du simulateur d'aspirateur sans fil

Application Windows (C# / WinForms, .NET 8) qui affiche en temps réel l'état
du firmware STM32 (Nucleo-F446RE) reçu par le port série USB du ST-Link.

## Fenêtre principale (style application mobile claire)
- **En-tête** : logo, pastille de connexion (vert = données OK), bouton **Port ▾** pour choisir le COM,
  **Connecter**, **Démo**, **Graphiques**
- **Sélecteur de mode** (Éteint / Éco / Max) : montre le mode choisi avec la gâchette
  (orange « Éco (réduit) » quand la batterie est faible, bandeau rouge en défaut)
- **Moteur** : hélice animée qui tourne à une vitesse proportionnelle à la PWM,
  jauge circulaire, texte d'état (démarrage progressif, en marche, arrêt en cours…)
- **Batterie** : icône remplie selon le niveau (vert / orange / rouge) avec le pourcentage au centre
- **Courant moteur** : en rouge au-dessus de 20 A, avec l'état de défaut
- **Bandeau rouge** en cas de surintensité
- Journal des trames brutes reçues, alerte si plus aucune trame depuis 1 s

## Fenêtre « Graphiques » (bouton en haut)
Trois courbes sur les 30 dernières secondes :
- Tension batterie (seuils 19,2 V et 18,0 V)
- Courant moteur (seuil 20 A)
- PWM moteur

## Lancer l'application
1. Ouvrir `AspiMonitor.csproj` dans **Visual Studio 2022** (charge de travail « Développement .NET Desktop »), puis **F5**.
   En ligne de commande : `dotnet run` dans ce dossier (SDK .NET 8).
2. Cliquer sur **« Démo »** pour tester sans la carte.

## Connexion à la Nucleo
1. Brancher la Nucleo en USB et **fermer tout autre moniteur série** (Arduino, PuTTY…).
2. Choisir le port avec le bouton **« Port ▾ »** (« STMicroelectronics STLink Virtual COM Port »), puis **« Connecter »**.

Paramètres série : **115200 bauds, 8N1** – USART2 sur la Nucleo.

## Format de trame envoyé par le STM32
Une ligne texte toutes les 100 ms :
```
$STAT,<etat>,<vbat_mV>,<courant_mA>,<pwm_%>,<defaut>\n
```
Exemple : `$STAT,ECO,22600,8500,60,0`

| Champ | Exemple | Description |
|---|---|---|
| etat | ECO | OFF, ECO, LOW_BAT, BOOST (mode Max), FAULT |
| vbat_mV | 22600 | Tension batterie en millivolts |
| courant_mA | 8500 | Courant moteur en mA |
| pwm_% | 60 | Rapport cyclique moteur |
| defaut | 0 | 0 = aucun, 1 = surintensité |

Les trames incomplètes ou corrompues sont ignorées par l'interface.
