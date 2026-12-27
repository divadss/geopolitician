# Průběh válek a rozsah nasazení

Novější [námořní kalibrace](naval-history.md) a [srovnání po změně](naval-history.csv)
zahrnují oddělené losování námořních střetů a vliv šířky celého bojiště.
Čísla níže zachycují původní běh. Volitelné třinácté pole účastníka v
`campaign-input.csv` udává průměrnou posádku lodi, výchozí hodnota je 210.


Ve World 2000 rozhoduje simulace každý den. Historické experimenty mají vlastní počáteční stavy. Všechny výsledky jsou výstupem modelu. Počet mrtvých ani datum míru se do simulace nepředávají jako cíl.

## Co ověřit v jednotlivých částech návrhu

| Body | Pravidla v denním kroku | Kde je ověřit |
|---|---|---|
| 1–3 | Přesun vojáků a techniky spotřebovává místa v přepravě. Zásobování má zvláštní rozpočet v tunách. Každý den se spotřebovává palivo, střelivo, jídlo a náhradní díly. | `DeploymentLogistics`, `CampaignModel.Consumption` |
| 4–6 | Oblast eviduje zůstatek každé komodity, místní výrobu, příjem z domácí sítě, předání, dodávky na cestě a skutečnou spotřebu. Sousednímu skladu může předat pouze včerejší přebytek po rezervaci vlastních potřeb. | `CampaignFreight.Supply`, `RegionalWarehouse` |
| 7–10 | Propustnost souvisí se stavem silnic a železnic, dostupnými prostředky a poškozením. Řidiči dočasně snižují civilní pracovní kapacitu. Při výpadku pomohou zásoby. Pohyb, obrana a útok mají jinou spotřebu. | `MovementDay`, `FieldOperations.Supply`, `SecuritySimulation` |
| 11–14 | Plán operace zachovává začátek a poslední revizi. Vyčísluje lidi, požadované vybavení a denní zátěž. Zohledňuje chybějící síly i před prvním střetem. Posily mohou mířit také ke klidnému úseku. | `ForcePlanning.Review`, `FormationDeployments` |
| 15–18 | Prvotní rozvinutí má vlastní kapacitu. Příprava, shromáždění, boj a reorganizace řídí priority. Plán počítá s očekávanými příjezdy do sedmi dnů. Zdroje se rozdělují částečně mezi požadavky. | `CampaignOrder`, `FieldOperations.Planning`, `AllocateGround` |
| 19–20 | Při dlouhém zablokování roste priorita průchozích směrů. Počet souběžných front omezuje síla armády, dostupné sousední oblasti a nedostatek velitelů. | `CampaignModel.FrontLimit`, `FieldOperations.Expand`, `FollowUp` |
| 21–24 | Propojené boje pokračují podél hranice i z předmostí. Délka linie ovlivňuje počet úseků, na velké frontě může být až pět směrů s vlastním tempem a postupem. | `FieldOperations.Contact`, `Combat`, `Sectors` |
| 25–30 | Držení pozice trvá i mimo aktivní boj. Jednotlivé úseky zachovávají místní postup, protiútok, opevnění a obklíčení. Aktivní sousední boje ovlivní rovnováhu na křídlech. | `ContactSector`, `FieldOperations.Combat`, `Pockets` |
| 31–33 | Skutečný stav útvaru se po ztrátách porovnává s tabulkovým. Při dělení se přenáší poměrná část. Zkušenost, únava, naplněnost, typ služby a dostupná technika ovlivňují připravenost. | `ArmyFormation`, `CampaignModel.Staffing`, `FormationDeployments.Plans` |
| 34–38 | Stupně 0 až 4 rozlišují klid, přípravu, povolání, vysoké nasazení a nouzi. Výcvik omezuje počet instruktorů, dostupné zásoby, výzbroj, rozpočet a civilní pracovní síla. Nouzově se zkracuje ze dvou měsíců na jeden. Po 365 dnech pozemní kampaně lze doplnit zmenšený fond záloh z nového ročníku. Státu se v jedné válce započítá den bojů nejvýše jednou, ať má otevřenou jednu frontu nebo deset. Pro výběr nástupního prostoru se uvažují jen činné fronty místních protivníků a spojenců s přítomnými vojáky. | `MilitaryAccounting.Settle`, `RotateReservists`, `GroundCampaign`, `SecuritySimulation` |
| 39–40 | Zranění přecházejí do léčení, návratu nebo dlouhodobých následků. Demobilizace uvolňuje zaměstnance po návratu útvaru. | `ConflictRecoveryCalendar`, `RecruitingState`, účty regionů |
| 41–45 | Námořní přeprava využívá vojenské kapacity a část civilní dopravy. Letadla i lodě se uvolní po cestě zpět. Zvlášť se evidují místa pro osoby a náklad. Spojenecký terminál vyžaduje souhlas, výsadek kapacitu předmostí. | `OverseasCalendar.Move`, `ReturnLift`, `MovementDay.Load` |
| 46–50 | Zázemí se rozvíjí podle dostupnosti. Výběr pobřeží zohledňuje cíl a přepravní možnosti. Do rizika lodí a posádek vstupuje nasazení. Zásobování na moři má dobu dodání. Výsadek přebírá jen svůj podíl zásob. Opravy obnovují část průchodnosti. | `OverseasCalendar.Theatre`, `CampaignFreight.Voyage`, `Land`, `ConflictRecoveryCalendar.Combat` |
| 51–53 | Pokračování již schválené operace má lhůtu až 120 dnů. Při změně vlády zůstane omezené původním mandátem, podporou, vyčerpáním a schopností pokračovat. Nový směr vyžaduje nové oprávnění. | `WarMandate`, `WarEffort.Renewed` |
| 54–57 | Vyjednávání běží i za bojů. Strategie hodnotí proveditelnost cíle, ústupky a tři druhy zátěže. Pokračování závisí na podpoře a významu cíle. | `WarStrategyCalendar`, `CeasefireNegotiations` |
| 58–60 | Klid, zamrznutí konfliktu, odchod jednotlivých spojenců a obnovení bojů mají oddělené podmínky. Obnovení po neúspěšných jednáních vyžaduje vypršení příměří. | `WarStrategyCalendar`, `SecuritySimulation`, `WarEffort` |
| 61–65 | Expozice je vážená podle hodin a intenzity úseku. Palba má nižší účinek v podpoře a týlu. I v den bez přímého střetu je možná omezená palba při aktivním rozkazu, dostupném dělostřelectvu a munici. | `ContactRisk`, `ConflictRecoveryCalendar.Exposure` |
| 66–70 | Úmrtí a návraty závisí na péči v zemi, dostupnosti v regionu a přetížení léčby. Rozpad, ústup a zajetí se vyhodnocují zvlášť. Civilní účty rozlišují přímé ztráty, přesuny obyvatel a další úmrtí při narušení služeb. | `ConflictRecoveryCalendar`, `ConflictImpacts`, `RegionalVitalBalance` |
| 71–74 | Samostatné historické scénáře mají rok, výchozí armády, rozdělení stran, techniku, přístup k základnám a předpokládanou kapacitu. | [Vstupy](campaign-input.csv), `HistoricalCampaigns` |
| 75–77 | Cíl, operační vzdálenost, přípravné období, data a rozsah pozorování zůstávají oddělené. Výstup po měsících uvádí počet dostupných běhů. | [Měsíční síly](historical-monthly.csv), [pozorování](field-strength.csv) |
| 78–80 | Samostatné ukazatele délky, síly, expozice, raněných a úmrtí. Automatické hledání společných koeficientů na šesti konfliktech, kontrola na třech dalších. | [Rozdělení výsledků](historical-distribution.csv), [průběh ladění](historical-fit.csv) |

Část pravidel už existovala ve [starším modelu nasazení](deployment.md). Tabulka uvádí souhrn fungování po propojení změn s těmito pravidly. Vozidla, lodě i výcviková místa se evidují souhrnně. Jedna jednotka požadované výbavy v plánu zastupuje přibližně stovku lidí. Počet skutečně dostupných kusů pro boj nadále vychází z inventáře. Přepočty na tuny, podíl civilních řidičů, výcvikové kapacity, délka platnosti mandátu a poměry ohrožení podpory a týlu jsou parametry modelu. Před dostupností skutečného osmnáctiletého ročníku se používá roční podíl 1/65 obyvatel. Nábor čerpá jen část ročníku a je omezený chybějícími zálohami.

## Historické vstupy a meze srovnání

V souboru `campaign-input.csv` odděluje svislá čára koalice. Každý účastník má v pořadí kód země, počet příslušníků v tisících, uvažovaný podíl nasazení, dny přípravy, dostupnost základny, počet děl, výcvik, zásobování, péči, podíl těžké techniky, dopravní dostupnost a počet plavidel v oblasti. Výchozí velikost ozbrojených sil vychází z [COW NMC v7](https://correlatesofwar.org/wp-content/uploads/NMCv7.zip), proměnné `milper` za předchozí rok. Kódy UKG, GRG a KUW jsou převedeny na GBR, GEO a KWT. Volba `--nmc cesta/NMCv7.zip` ověří všech 22 výchozích stavů proti původnímu archivu. Počet lidí ve stálé armádě neurčuje počet vojáků v oblasti.

Skupiny států představují hlavní strany, seznam nemusí zahrnovat každou jednotku či místního účastníka. Výzbroj v oblasti, dostupnost základen, rozdělení sil, terén, intenzita, příprava a civilní expozice jsou pracovní scénářové předpoklady. Plná historická měsíční řada těchto údajů chybí. Skutečné počty při výsadku, v oblasti a při soustředění mají [samostatné zdroje](field-strength.csv). U amerického rozmístění během Desert Shield používáme pro počáteční fázi srpen až říjen 1990. U výsadku ve Falklandách měříme první vlnu bez ohledu na datum. U ostatních měsíčních bodů srovnáváme maximum v uvedeném měsíci. U britského počtu za celou válku v Zálivu jde o přibližné srovnání s maximem. Měsíční výstup uvádí medián maxim mezi běhy přítomnými v daném měsíci. Pozdější měsíce tak mohou obsahovat jen dlouhé konflikty.

Pro délku a úmrtí slouží [COW a UCDP](ground-reference.csv). U Gruzie a Karabachu je délka samotné války 5 a 44 dní, zatímco záznamy UCDP se vztahují na kalendářní rok. U Ukrajiny je 1 042 dní mezi 24. únorem 2022 a koncem sledování dolní mez. V 18 bězích z 30 konflikt pokračoval do hranice pozorování. Ostatní scénáře končí nejpozději po 3 650 dnech. U Íránu a Iráku na tuto hranici narazilo 7 běhů. Sloupec `censored` vyjadřuje počet běhů zastavených horizontem.

[Doplňková ověření](campaign-checks.csv) používají i sekundární souhrny, někdy jen za jednu stranu. Pro Falklandy uvádí Imperial War Museums 904 mrtvých příslušníků obou armád a tři civilisty. V tabulce je tato alternativa vedle 1 001 vojenských úmrtí podle COW. Dolní mez splněná při vyšším výsledku má odchylku nula. Prázdné pole znamená chybějící srovnatelnou referenci. Zejména síla na bojišti neříká, kolik lidí bojovalo současně v první linii. Srovnatelné počty hodin boje, dnů kontaktu a současně zapojených lidí zatím chybějí.

## Kalibrace

Redukovaný denní model používá společnou spotřebu, propustnost, zásoby, šířku bojů, výpočet expozice, úmrtnosti, ztrát plavidel a odolnosti. Vlastní zjednodušená pravidla řídí změny sil, postup k cíli, civilní expozici a konec operace. Ekonomika, jednotlivé letecké mise, vnitřní politika a každodenní rozhodování spojenců z plné hry se zde samostatně nevyhodnocují. Výstup vyjadřuje očekávané počty, které mohou být desetinné.

Každý ze čtyř parametrů se postupně zkouší s hodnotami 0,7 až 1,3 v pěti krocích. Pro každého kandidáta se posuzuje šest shodných seedů na každém ze šesti trénovacích konfliktů. Kritériem je průměr absolutní logaritmické odchylky přes konflikty, uvnitř konfliktu mají stejnou váhu délka, úmrtí a dostupná měření síly souhrnně. Doplňková ověření do výběru nevstupují. Výsledné hodnoty jsou 1,3 pro zásobování, 1,3 pro kapacitu fronty, 0,7 pro setrvání a 1,3 pro intenzitu ztrát. Všechny leží na hranici zkoušeného intervalu. Jde o výsledek omezeného hledání.

Pro závěrečné srovnání se každý konflikt počítá se seedy 1 až 30 jak s výchozími jednotkovými koeficienty, tak po ladění. Tabulka používá mediány. Soubor s rozděleními obsahuje také 10. a 90. percentil. U COW se sledují vojenská úmrtí, u UCDP vojenská i přímá civilní dohromady.

| Konflikt | Délka ve dnech | Reference úmrtí | Medián úmrtí | Odchylka |
|---|---:|---:|---:|---:|
| Kargil | 63,5 | 1 172 | 1 250 | +6,7 % |
| Falklandy, kontrola | 104 | 1 001 | 792 | −20,9 % |
| Irák 2003 | 43,5 | 7 173 | 6 025 | −16,0 % |
| Náhorní Karabach | 41 | 7 646 | 5 952 | −22,2 % |
| Gruzie, kontrola | 6 | 621 | 686 | +10,5 % |
| Perský záliv | 195 | 41 466 | 30 686 | −26,0 % |
| Etiopie a Eritrea, kontrola | 1 211 | 120 000 | 95 143 | −20,7 % |
| Írán a Irák | 3 352,5 | 1 250 000 | 1 268 251 | +1,5 % |
| Ukrajina | 865,5 | 242 368 | 215 475 | −11,1 % |

V porovnání s původním modelem klesla průměrná absolutní procentní odchylka mediánů úmrtí z 34,7 % na 15,1 %. Medián absolutních odchylek klesl ze 17,4 % na 16,0 %. U délky klesl průměr z 36,3 % na 16,6 %. Všech devět konfliktů splnilo toleranci 35 % u úmrtí a 30 % u délky. Vyšlo také všech devět kontrol síly s tolerancí 25 %, čtyři kontroly raněných s tolerancí 35 % a tři kontroly civilních úmrtí s tolerancí 50 %. Některé kontroly mají pouze dolní mez. Jde o shodu mediánů, jednotlivé běhy mohou ležet daleko mimo toleranci. U Ukrajiny končí 14 z 30 běhů časovou hranicí pozorování, u Íránu s Irákem sedm desetiletým limitem experimentu.

Tři kontrolní konflikty zůstaly mimo automatický výběr čtyř koeficientů. Při opravách mechanismů jsme ale znali také jejich výsledky. Pro nezávislé ověření přenositelnosti na jiné války by bylo potřeba doplnit další konflikty. [Opakování s hodnotami generátoru 31 až 60](historical-replication.csv) měří citlivost na náhodu ve stejných scénářích. Po jeho první verzi jsme doplnili vstupy průzkumu. [Závěrečná kontrola 61 až 90](historical-verification.csv) proběhla po uzavření modelu. Ve všech třech sadách prošlo všech devět kontrol délky a úmrtí. Průměrná absolutní procentní odchylka úmrtí ve druhé sadě byla 15,9 % a ve třetí 13,5 %. U délky šlo o 16,3 % a 16,1 %.

Některé ukazatele se zhoršily. První sada dává například pro Ukrajinu kratší trvání a nižší úmrtí než dřívější model, u Etiopie s Eritreou podhodnocuje počet úmrtí o 20,7 %. Údaje z konfliktů s neukončeným pozorováním mají jen dolní mez délky.

### Co se změnilo

- Připravené síly s místní základnou začínají s posádkou odečtenou ze společného limitu. Výchozí podíl závisí na podílu vyčleněných sil a poměru šířky fronty k velikosti armády. Pozdější přesun doplňuje jen chybějící část. Zámořský kontingent nemůže automaticky zvýšit svůj mandát podle růstu domácích záloh.
- Počet zasažených dělostřelbou závisí na hustotě děl, zásobách, průzkumu, krytí a hodinách kontaktu. Dodatečný účinek úvodní palby klesá exponenciálně s časovou konstantou pět dní. Za den je omezen 3,5 % osob ve střetu před zohledněním zúžených přístupů. V horských průsmycích a koridorech mají vojáci menší možnost rozptýlit se. V plné hře se zúžený přístup odvozuje z terénu, šířky a počtu dostupných zásobovacích cest.
- U hřebenů omezuje přísun přístupnost a opevnění. Děla mohou krýt úzkou cestu z týlu. U ostrovů se nástupní vlna omezuje připravenou kapacitou a dostupnými plavidly. Jedna loď má pro tento experiment kapacitu nejvýše 250 osob na vlnu. Břemeno opakovaného doplňování ztrát zvyšuje vyčerpání. Časný zásah obydlené oblasti má vyšší dopad před evakuací.
- Při osvobozovací operaci se mezi shromážděním 62 % a 82 % plánovaných sil může rozběhnout samostatná letecká příprava, pokud má koalice převahu ve vzduchu. Výpočet používá velikost kontingentu, tempo, zásobování, převahu, techniku a opevnění. Zasažení ubývají z nasazeného stavu ještě před pozemním bojem. U Perského zálivu připadlo na tuto fázi v mediánu 43 dní a 22 541 vojenských úmrtí. To je výstup modelu bez samostatného ověření rozdělení ztrát podle příčiny.
- Historický experiment používá pro dva doložené scénáře explicitní průzkum a protiopatření. [CSIS](https://www.csis.org/analysis/air-and-missile-war-nagorno-karabakh-lessons-future-strike-and-defense) popisuje v Karabachu součinnost dronů s dělostřelectvem a mezeru v obraně proti dronům. [RUSI](https://www.rusi.org/explore-our-research/publications/special-resources/preliminary-lessons-conventional-warfighting-russias-invasion-ukraine-february-july-2022) dokládá význam průzkumu a vysoké ztráty bezpilotních prostředků na Ukrajině. Sloupce `observationA/B` a `counterA/B` v [otevíracích stavech](campaign-input.csv) jsou odhady v rozsahu 0 až 1. Prázdné hodnoty vynechávají tento dodatečný efekt. Účinnost průzkumu klesá s rušením, slabým výcvikem a nedostatkem zásob. Pozorování částečně snižuje ochranu krytu při výpočtu expozice, fyzické opevnění se nemění. Ve World 2000 už průzkum a rušení závisejí na vývoji schopností v denním kroku. Hodnoty z historických bitev se do běžné hry nekopírují.

Číselné parametry těchto zjednodušení jsou herní předpoklady. Historický experiment nepřenáší předem určené výsadky, počty obětí ani data uzavření míru do World 2000.

## Reprodukce

Z kořene repozitáře s .NET 11 a Pythonem 3.10 nebo novějším lze výsledky získat těmito příkazy.

```sh
dotnet build src/WorldSim.Cli -c Release
python3 scripts/historical-campaigns.py --fit --replicate --out .local/fit
python3 scripts/historical-campaigns.py --out .local/production
python3 scripts/test-ground-calibration.py
python3 scripts/ground-calibration.py --quick --jobs 3 --out .local/main --baseline docs/calibration/deployment-results.csv
python3 scripts/ground-calibration.py --joint-seeds 42 17 81 22 --jobs 2 --out .local/joint --baseline docs/calibration/deployment-results.csv
```

První historický příkaz hledá koeficienty. Druhý používá přímo výchozí hodnoty hry. Oba mají vrátit stejné rozdělení při stejné verzi modelu. Ladění nikdy nemění běžící hru ani automaticky nepřepisuje zdrojové soubory. V plném světě obsahují [výsledky](campaign-model-results.csv), [měsíce](campaign-model-monthly.csv) a [rozklad změn](campaign-model-effects.csv) vždy nejprve hlavní běhy a pak čtyři další seedy. [Srovnání konfliktů](campaign-model-comparison.csv) a [sil](campaign-model-strength.csv) pocházejí z hlavního běhu. Výchozí státy, zbraně, aliance a politické cíle odpovídají World 2000. Historické výsledky proto nelze přenášet přímo na tuto variantu.

## Dřívější kontrola v plné hře

Následující výsledky zachycují stav před opravami přepravy a letecké kampaně. Aktuální výsledky popisuje [audit devíti válek](war-audit.md).

Ve stejných devíti dvojicích států s počátkem 1. ledna 2000 klesl medián absolutní odchylky úmrtí proti historickým hodnotám z 91,8 % na 88,6 %. Pro každou dvojici se zde používá jediný seed a společný výchozí rok. Tato kontrola ukazuje, jak silně výsledek závisí na výchozím stavu. Zlepšení ve zjednodušeném experimentu se v plném světě projevilo jen částečně.

* V 71 dnech mezi Indií a Pákistánem se počet vojenských úmrtí zvýšil z 1 307 na 2 210. Hra soustředila mnohem větší síly, než odpovídají omezenému konfliktu v Kargilu.
* U Falkland se po oddělení zásob pro výsadek od zásob lidí na cestě zvýšilo britské maximum na souši z 12 v meziverzi na 3 666. První vlna čítala 1 833 lidí. V konečném běhu došlo jen na 12 dní oboustranného kontaktu a 21 vojenských úmrtí. Předchozí verze v repozitáři vykázala 32 dní kontaktu a 82 úmrtí.
* USA měly v oblasti Iráku nejvýše 25 452 příslušníků. Británie se k této válce nepřipojila. Ve scénáři Iráku s Kuvajtem se nepřipojily USA ani Británie. Pro chybějící spojence zůstává síla bez hodnoty.
* Írán a Irák uzavřely dohodu už 25. listopadu 2000. Kvůli kratšímu trvání jsou ztráty řádově menší než v osmileté válce. Ve válce Ruska proti Ukrajině vyhodnotila ruská vláda cíl jako splněný a 23. září 2000 byla uzavřena dohoda.
* V kontrolním konfliktu Itálie s Vatikánem zůstaly vojenské ztráty za 30 dní nulové.

U hypotetické války velmocí žádný známý historický počet úmrtí neexistuje. V hlavním běhu probíhaly pozemní operace v polském Pomořsku a na Severních Marianách. Na moři zahynulo 23 406 příslušníků námořnictev. Celkem bylo zaznamenáno 136 637 případů zranění vojáků. První přesun po moři byl zaznamenán 1. června 2000, samostatný letecký přesun pozemních vojsk v tomto běhu evidován nebyl. Po dobu 448 dnů války nebyla otevřená pozemní fronta.

## Rusko a Čína proti USA

Výchozí svět začíná 1. ledna 2000. Rusko vyhlašuje válku USA a Čína vstupuje na ruské straně před prvním krokem. Reakce dalších účastníků řídí hra. Horní mez běhu je 1 096 dnů, po dohodě se sleduje ještě sedm dnů pro uzavření účtů. Počet dnů do dohody je rozdíl kalendářních dat. Dny pozemního kontaktu se počítají jen jednou i při bojích na více frontách.

| Seed | Dohoda | Dnů do dohody nebo konce | Dny bojů | Pozemní kontakt | Padlí na frontách | Vojenská úmrtí celkem | Přímá civilní | Nepřímá civilní |
|---|---|---|---|---|---|---|---|---|
| 2000 | 2002-01-26 | 756 | 430 | 285 | 24 757 | 56 437 | 493 | 1 259 |
| 17 | 2001-07-28 | 574 | 330 | 175 | 1 627 | 29 663 | 163 | 740 |
| 22 | 2001-12-22 | 721 | 434 | 281 | 23 635 | 58 398 | 453 | 1 071 |
| 42 | 2001-08-25 | 602 | 391 | 287 | 25 656 | 59 800 | 403 | 884 |
| 81 | 2001-12-22 | 721 | 485 | 397 | 23 809 | 54 139 | 347 | 916 |

Medián trvání do dohody je 721 dnů. Proti předchozí verzi na stejných pěti seedech se medián dnů s pozemním kontaktem snížil z 304 na 285, medián součtu člověkodnů v kontaktu vzrostl z 5 863 167 na 12 079 011 a medián vojenských úmrtí vzrostl z 24 514 na 56 437. Samotný růst ztrát nepotvrzuje věrohodnost modelu.

### Hlavní běh se seedem 2000

| Země | Vojenská úmrtí | Ranění vojáci | Maximum v oblasti | Maximum u pozemních front | Maximum v první linii |
|---|---|---|---|---|---|
| Rusko | 30 654 | 79 970 | 265 913 | 155 488 | 28 332 |
| Čína | 13 339 | 19 649 | 321 886 | 5 945 | 3 337 |
| USA | 5 299 | 10 081 | 170 748 | 11 900 | 8 254 |

Maxima nastávají v různých dnech. Celkové ztráty zahrnují i další členy koalic. Počty raněných vyjadřují případy během války. Úmrtí na následky zranění jsou už zahrnuta v celkových úmrtích.

### Průměrná přítomnost v oblasti a v první linii

V každém poli je průměrný denní počet přítomných v celé oblasti a za lomítkem počet přímo v první linii. Závěrečné období může být kratší.

| Měsíce války | Rusko | Čína | USA |
|---|---|---|---|
| 1–3 | 32 440 / 0 | 83 980 / 0 | 67 075 / 0 |
| 4–6 | 138 269 / 15 134 | 168 828 / 510 | 129 129 / 1 319 |
| 7–9 | 213 155 / 25 646 | 218 520 / 1 839 | 150 163 / 4 970 |
| 10–12 | 243 306 / 24 281 | 269 378 / 2 593 | 169 106 / 7 510 |
| 13–15 | 98 325 / 809 | 279 619 / 810 | 153 107 / 2 471 |
| 16–18 | 120 616 / 0 | 305 037 / 0 | 144 276 / 0 |
| 19–21 | 125 298 / 0 | 321 261 / 0 | 143 890 / 0 |
| 22–24 | 123 751 / 0 | — | 143 637 / 0 |
| 25 | 122 830 / 0 | — | 143 637 / 0 |
