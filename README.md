# Chipscanner voor Windows

Chipscanner leest het chipnummer van een dier en toont groot op het scherm
welk dier het is. Met de stem aan spreekt hij de naam ook hardop uit.
Zo kun je bijvoorbeeld twee zwarte katten uit elkaar houden, ook als je
blind bent. Met de stem uit is het programma ook handig voor ziende
mensen, bijvoorbeeld in een dierenasiel of bij de dierenarts.

Het programma is helemaal met het toetsenbord en met NVDA te bedienen.
De volledige handleiding zit in het programma zelf: druk op F1 of ga naar
menu Help, Handleiding.

## Downloaden

Ga naar [Releases](https://github.com/MvdLindt/chipscanner-windows/releases)
en download de nieuwste versie:

- `Chipscanner-1.4.5-installer.exe` — installer met snelkoppelingen op
  het bureaublad en in het startmenu. Aanbevolen. Dezelfde installer
  staat er ook als `Chipscanner-installer.exe` met vaste naam.
- `Chipscanner-Windows-1.4.5.zip` — losse bestanden. Pak de zip uit en
  start `Chipscanner.exe`. De bestanden `ChipscannerStem32.exe` en de
  mappen `tessdata`, `x64` en `x86` moeten naast `Chipscanner.exe`
  blijven staan.

Je hebt geen .NET nodig: alles zit in het programma zelf. Windows kan bij
de eerste start waarschuwen dat de maker onbekend is, omdat het programma
niet digitaal ondertekend is. Kies dan Meer informatie en Toch uitvoeren,
als je het bestand hier vandaan hebt gedownload.

## Wat heb je nodig?

Een chipreader die het chipnummer als toetsenbordaanslagen naar de pc
stuurt, gevolgd door Enter. Dat kan via een USB-dongle, een USB-kabel of
Bluetooth, als de reader maar in toetsenbordstand staat. Zet de cursor in
Chipscanner, scan het dier, en de naam verschijnt. Er hoeft niets in een
tekstvak.

## Dieren toevoegen

Ga naar menu Instellingen, Dieren bewerken. Zet een dier per regel:
`naam;chipnummer`, het chipnummer heeft 15 cijfers.

Weet je het nummer niet? Scan het dier. Chipscanner toont dan
"Niets gevonden" en het nummer. Druk op F2 om het nummer te kopieren, ga
naar Dieren bewerken en plak het achter de naam en een puntkomma.
Opslaan, en de volgende scan geeft de naam.

Er staan geen ingebouwde dieren in het programma. Jouw dieren, logboeken
en paspoorten staan alleen op je eigen pc, in de map
`AppData\Chipscanner`, en blijven bij een update gewoon staan.

## Belangrijkste functies

- Naam groot op het scherm en hardop uitgesproken, of stem uit en alleen
  scherm.
- Stem kiezen uit geinstalleerde SAPI5-, Windows OneCore- en
  eSpeak NG-stemmen, gegroepeerd per synthesizer zoals in NVDA.
- Kleurenschema's voor kleurenblindheid en slechtziendheid, onder andere
  geel op zwart, zwart op geel en geel op blauw, plus een
  dyslexievriendelijk lettertype en grotere letters.
- Logboek per dier, bijvoorbeeld voor medicijnen of gewicht.
- Dierenpaspoort bewaren en pagina's met OCR laten voorlezen.
- Automatische backup met instelbaar interval (dag, week, maand of handmatig) naar een map die je zelf kiest,
  bijvoorbeeld in je Google Drive-map. Laatste tien backups bewaard,
  terugzetten kan ook.
- Updatecontrole op GitHub, hooguit een keer per dag, alleen een melding
  met downloadpagina. Installeren doe je zelf.
- Dump van de chipreader openen en opslaan als tekstbestand.

## Sneltoetsen

| Toets | Wat |
|---|---|
| F1 | Handleiding |
| F2 | Chipnummer kopieren |
| F3 | Naam nog een keer uitspreken |
| F4 | Chipnummer cijfer voor cijfer uitspreken |
| F5 | Dump openen uit tekstbestand |
| F6 | Laatste dump opslaan |
| F7 | Stem kiezen, of geen stem |
| F8 | Logboek van het laatst gescande dier |
| F9 | Dierenpaspoort van het laatst gescande dier |
| F11 | Volledig scherm aan of uit |

F10 is de menubalk van Windows en F12 blijft vrij voor NVDA.

## Privacy

Alle gegevens blijven op je eigen pc. Chipscanner stuurt niets naar
internet, behalve de updatecontrole bij GitHub. Een backup gaat alleen
naar de map die je zelf kiest.

## Zelf bouwen

Je hebt de .NET SDK 10 nodig en, voor de installer, NSIS. Daarna:

```powershell
.\build.ps1
```

Dat downloadt het Nederlandse OCR-taalbestand, bouwt Chipscanner en de
32-bit stemhelper als zelfstandige exe-bestanden en zet alles klaar in
`dist\Chipscanner`, plus een zip en, als NSIS er is, de installer.

## Licentie

Chipscanner is vrije software onder de
[GNU General Public License versie 3](LICENSE). Je mag het programma
gebruiken, aanpassen en doorgeven. Wie een aangepaste versie verspreidt,
moet de broncode erbij geven onder dezelfde voorwaarden. Zo blijft het
programma voor iedereen vrij en kan niemand het achter een betaalmuur
zetten.

Gemaakt door Marcel van de Lindt, die zelf blind is en het programma
dagelijks gebruikt voor zijn katten Mila en Luna.

Downloadpagina met uitleg: https://mvdl.nl/chipscanner/

Vragen of tips? Mail naar chipscanner@mvdl.nl. Het programma is gratis.
Een donatie is welkom, maar niet verplicht; mail mij als je iets wilt
geven.
