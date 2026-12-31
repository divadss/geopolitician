# Velení a zásobování bojišť

Denní výpočet používá regiony, účastníky aktuální epizody a skutečně nasazené síly. Hráč určuje politické podmínky v [Kanceláři vlády](PLAYER-DECISIONS.md#meze-války). Plánování, dopravu, průběh bojů a evakuaci řeší simulace. Stejná pravidla platí i pro nově vzniklé státy.

## Vazby v simulaci

| Body návrhu | Uplatnění |
|---|---|
| 1–3 | `FieldOperations.Geography` ukotví osu boje a polohu uzlů. Vzdálenost od sídelního středu rozlišuje centrum, předměstí a venkov. Směry přístupů vycházejí ze sousedních regionů. |
| 4–7 | Katalog poskytuje polohu přístavů a letišť. Podíl vody a členitost terénu určují říční překážky, koridory v horách a obtížnost pohybu mimo ně. Mosty, průsmyky a zástavba jsou regionální aproximace. Po rozdělení sektorů zůstávají na stejném místě v souřadnicích fronty. |
| 8–10 | Při obklíčení pomůže držený dopravní terminál uvnitř kapsy jen při funkční trase a dodávce. Podíl území, obyvatel a infrastruktury se počítá samostatně. Sporný pás se nepřiděluje. Délka rozdělení sama nemění svrchovanost. |
| 31–36 | `ForwardSupply` rozděluje dostupné střely podle kategorie, kapacity, vojáků a dopravní dostupnosti. Předsunuté množství je součástí státního účtu. `MissileLogistics` odepisuje vydané střely právě jednou. Typy střel, náboje, náhradní díly a přísun do skladů mají oddělené účty. |
| 37–40 | Civilní doprava a vojenské rezervace sdílejí propustnost. Přetížení, počet mobilizovaných a kvalifikace ovlivňují dostupnost řidičů, opravářů a provozuschopnost dopravy. Nové zázemí postupně nabývá kapacity. |
| 11–15 | `CampaignCommand` plánuje celostátní priority. Každá strana fronty má vlastní rozkaz, návaznou operaci, den provedení a přezkumu. Výběr postupu v sektoru zohledňuje místní situaci. |
| 16–20 | Přetížení počtem operací a politické napětí snižují účinek rozkazů. Neúspěšný postup vede k přeskupení a změně těžiště. Zkušenost země přetrvá mezi válkami. |
| 21–24 | Střet, bitvu, ofenzivu a kampaň rozlišuje skutečný kontakt, síla, tempo a délka boje. Příprava a únava se mění pro každý úsek i stranu zvlášť. |
| 25–30 | Vyčerpané jednotky ustupují organizovaně, ve zmatku nebo při úplném rozpadu. Opuštěná technika a zajatci se vypořádávají v existujících účtech. Místní protiútok může využít vyčerpanou protistranu. Druhé linie, trosky a doba stabilizace ovlivňují další postup. |
| 41–46 | Útvary nesou zkušenost, dny součinnosti a praxi posádek i štábů. Sloučení váží praxi počtem lidí, doplnění rekruty ji ředí. Rozdílné generace techniky a nově převzatá výzbroj snižují součinnost. |
| 47–50 | Opravny pracují s kategorií, typem a generací. Rozlišují opravitelné poškození, zničení, opuštění a převzetí. Kontrola neznámé výzbroje je pomalejší. Výcvik reaguje na dostupnost instruktorů. |
| 51–56 | `AirBalance` rozlišuje místní denní a noční převahu, přetížení, rušení, potlačení a poškození dráhy. Hlášení letů rozlišuje počasí, financování, dostupnost základny, piloty, palivo, střely a tankování. |
| 57–60 | Technika, údržba, únava, průmyslové dodávky a nácvik omezují počet a úspěšnost letů. Adaptace zvyšuje využitelnost dostupných prostředků. Letopočet a technologické schopnosti dál určují dostupnost dronů. |
| 61–66 | `ConflictRecoveryCalendar.Naval` odděluje kontrolu námořních přístupů od jejich ohrožení. Ponorky, miny a doprovod ovlivňují pojistné a kapacitu. Opotřebení vynucuje střídání hlídek. Opravy v zahraničí mají menší účinek. |
| 67–70 | Rozvoj předmostí podle průběhu prací zvyšuje vykládku. Dlouhodobá nosnost je samostatnou podmínkou. Evakuace vyčerpaného oddílu potřebuje prostor na lodích a přístup do přístavu. Doprovod v ohrožených vodách zvyšuje výdaje. |
| 71–77 | `FieldOperations.Theatre` odděluje přítomnost a odhad síly. Zprávy o zásobách a pohotovosti stárnou. Klamání, záměny, spojenecká důvěra a výpadky spojení ovlivní rozhodování. |
| 78–80 | Generální štáb potvrzuje ztráty se zpožděním. Personální bilance se uzavírá ihned. Obnovený kontakt umožní zkontrolovat starší zprávu a upravit její důvěryhodnost. |
| 81–85 | Pracovní zátěž závisí i na průmyslovém podílu regionu. Roční nábor zohlední už přijaté rekruty daného ročníku. Domovské regiony a stávající evidence zraněných a invalidních vojáků zachovávají místní následky. Trauma a charakter války ovlivňují snášenlivost ztrát. |
| 86–90 | Spolupráce obyvatel a paralelní správa se mění podle přítomnosti a zásobování okupační síly. Povstání má odlišné podmínky začátku a ústupu. Dopad se promítá do nákladů, bezpečnosti a v případě vojenského neúspěchu do politického tlaku. |
| 91–95 | Mandát uchovává meze války. Platí jen pro příslušnou vládu a epizodu. Dosáhnutí meze omezuje další ofenzivu a nemění pravidla pro podpis míru. |
| 96–98 | Mapa zobrazuje intenzitu, nedostatek zásob, přetížení tras a skutečně zaznamenané linie před 7, 30 nebo 90 dny. Chybějící den se nedopočítává. |
| 99–100 | Při návratu hráče jsou k dispozici aktualizované zprávy. Závěrečné hodnocení uvádí hlavní pozorovaný faktor podle dosažení cíle, přístupu, zásob, ústupů, nákladů a podpory. Jde o shrnutí pozorování, nikoli důkaz jediné příčiny. |

## Kontrola

`TheatreTests` ověřují prostorové dělení, zásoby, omezení postupu, hlášení, údržbu a pojištění. `WorldIntegrationTests.PeaceMode` prověřují podání, schválení a revizi pokynu. Mapové testy kontrolují i práci s chybějící historií.

Vedle standardní desítky lze spustit doplňkovou sadu v plném světě.

```sh
python3 scripts/war-series.py /tmp/world-war-check --cases korea gulf central indochina kurils --seeds 42 100
```

Scénáře zasahují pouze do počátečního zadání války. Denní kontrola hlásí překročení kapacity a nesoulad předsunuté a státní zásoby. Pokles přidělených sil při přerušení tažení je diagnostické upozornění. Při interpretaci je třeba zkontrolovat návraty, změny útvarů a účet skutečných ztrát.
