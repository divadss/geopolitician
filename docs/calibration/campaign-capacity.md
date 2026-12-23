# Zásobování, personál a výdrž ve válce

[Navazující opravy, nové měření a nasazení mobilizovaných sil](campaign-continuity.md)

Tento přehled popisuje změny ve World 2000. Model pracuje s agregovanými skupinami techniky a s národními účty. Historické vstupy leží mimo herní katalog. Výsledky jiné země se stejnou výzbrojí a podmínkami procházejí stejnými pravidly.

## Přehled 30 bodů

| Bod | Co se v simulaci děje | Kde ověřit |
|---|---|---|
| 1 | Z přidělené techniky se odečte přeprava, dlouhodobý sklad, neprovozuschopné kusy a pohotová rezerva. Použít lze jen kusy s posádkou. Sklad a neprovozuschopné kusy jsou podmnožiny celkové rezervy. | FieldOperations.Equipment, FieldLot |
| 2 | Národní účet rozlišuje tankovou munici, dělostřelecké granáty, rakety, pěchotní a leteckou munici. Každý typ se vyrábí, čerpá a doplňuje samostatně. | WarProduction, CampaignCapacityModel.Issue |
| 3 | Náhrady tanků, jiných obrněnců a děl se objednávají jen proti skutečnému deficitu. Základní lhůty 150, 60 a 90 dní prodlužují dovozní omezení. Denní práci agregují týdenní dávky. | CampaignCapacityModel.Close, FieldOperations.Inventory |
| 4 | Přetížená trasa omezuje zásobování zvlášť při koncentraci velkých sil. Ženisté část ztráty průchodnosti zmírňují. | FieldOperations.Combat |
| 5 | Kapacita lodí vychází z rolí a dostupnosti plavidel. Civilní přeprava nabíhá postupně, závisí na zatížení, blokádě a ztrátách. Kapacitu sdílejí lidé i náklad. | OverseasCalendar, Projection, BridgeTransport |
| 6 | Stát odděleně sleduje aktivní vojáky, účast na frontách a vojáky v kontaktu. Účast spojenců se rozděluje podle jejich skutečného podílu. | WarProduction.Close, CampaignCapacity |
| 7 | Ztráty snižují zkušenost důstojnického sboru a dostupnost specialistů. Jejich obnova vyžaduje výcvik. | WarProduction.Produce, CampaignCapacityModel |
| 8 | Rozsah mandátu mění počet účastníků a šířku bojů. Ztráty závisejí na délce skutečného kontaktu, intenzitě, hustotě sil a zázemí. | WarEffort, ConflictRecoveryCalendar |
| 9 | Generace těžké techniky ovlivňuje bojový účinek, podíl uložených strojů i zranitelnost. | FieldOperations.Equipment, FieldOperations.Workshops |
| 10 | Pozemní výcvik reaguje na mobilizaci, letecký na dostupnost pilotů a námořní na dostupnost paliva. | CampaignCapacityModel, AirCampaignCalendar, OverseasCalendar |
| 11 | Stáří, dostupnost dílů, místní podmínky, opraváři a vyprošťovací kapacita určují poruchy a údržbu. | FieldOperations.Workshops, FieldOperations.Inventory |
| 12 | Při nedostatku dílů může dílna rozebrat těžce poškozený stroj pro lehčí opravy téže role a generace. Vyřazení se započítá pouze jednou. | FieldOperations.SettleLand |
| 13 | Využitelnost spojenecké munice a náhradních dílů se počítá zvlášť podle technologického rozdílu, skladby výzbroje a spojenectví. Palivo se převádí beze srážky. | WartimeDiplomacy |
| 14 | Pilotované stroje a úderné drony čerpají zásobu přesné munice. Protilodní střely mají samostatný zásobník. Jednorázové prostředky se neúčtují navíc jako nesené pumy. | AirCampaignCalendar.Flights |
| 15 | Účinek protivzdušné obrany závisí na úrovni systému, senzorech, výcviku a rušení. | AirCampaignCalendar.Flights |
| 16 | Elektronické prostředky omezují průzkum, spojení a navádění protivníka. Rušení má nižší účinek proti protivníkovi s vlastními prostředky. | FieldOperations.Command, FieldOperations.Combat |
| 17 | Ženisté pomáhají s překážkami, přechody a dopravním přetížením. Podmínkou je přítomnost provozuschopných jednotek. | FieldOperations.Combined, FieldOperations.Combat |
| 18 | Při ústupu a obklíčení roste riziko zanechání zasažené techniky. Kořist musí nejprve projít kontrolou. | FieldOperations.CloseField, FieldOperations.Service |
| 19 | Rostoucí mobilizace a úbytek specialistů snižují výcvik doplňků. Zlepšení trvá déle než propad. | CampaignCapacityModel.Close |
| 20 | Profesionálové, branci, rezervisté a mobilizovaní vstupují do výpočtu s různou průpravou, kterou mění výcvik a zkušenost. | CampaignCommand.StandingQuality, FieldOperations.Combat |
| 21 | Doktrína vychází z vybavení, záloh a výcviku. Změnu omezuje doba přeškolení a kvalita velení. | CampaignCommand.Review |
| 22 | Velitelství se učí z nedostatku dodávek, izolace a narušení bojeschopnosti. Zkušenosti mění posouzení rizika i rychlost přeškolení. | WarProduction.Produce, CampaignCommand |
| 23 | Při neúspěchu, ztrátách a poklesu podpory lze omezit původní cíl a změnit nasazení. | WarStrategyCalendar, WarEffort.LocalObjective |
| 24 | Rozpor mezi prioritou cíle, podporou a vojenským vyčerpáním zhoršuje koordinaci vlády a velení. | WarProduction.Close, CampaignCommand |
| 25 | Toleranci vůči ztrátám ovlivňují ohrožení území, veřejná podpora a únava. | WarStrategyCalendar |
| 26 | Morálka, výcvik a izolace určují dezertování. Jednotka může odmítnout rozkaz nebo se vzdát. Zajatci se oddělí od mrtvých. | FieldOperations.Combat, ConflictRecoveryCalendar |
| 27 | Intenzivní mobilizace a ztráty omezují kvalifikovanou práci i po odeznění válečné konverze. | SecuritySimulation, CampaignCapacityModel |
| 28 | Závislost na pomoci roste podle skutečného podílu dodávky na zásobách příjemce. Stejná zásilka má vyšší váhu v malé vyčerpané armádě. | WartimeDiplomacy, WarStrategyCalendar |
| 29 | U spojenců s malým vlastním ohrožením a bez pokroku klesá podpora. Územní rozsah závazků se zohledňuje při konzultaci i při dobrovolném přistoupení. | CoalitionDiplomacy, CollectiveDefense, DefensePact |
| 30 | V míru dále běží rozpracované opravy, výroba, výcvik i postupná obnova pracovní síly. Konec války nevynuluje škody. | WarProduction.Open a Close, FieldOperations.Inventory |

## Historické vstupy a meze

[Profily](campaign-profiles.json) platí výhradně pro příkaz `campaign-trials`. Pořadí hodnot odpovídá typům `GroundMix`, `AircraftMix.Roles` a `FleetMix`. U flotily je poslední položkou navíc počet nosičů. Nevyplněné kategorie přebírají [výchozí katalog](hardware-2000.md) a [letecké role](aircraft-2000.md). Technologický čas leteckých schopností a dronů se posouvá podle roku konfliktu. Ekonomika, populace, instituce, základny a převážná část diplomacie zůstávají na začátku roku 2000.

- Základ dodaly výkazy [rDMC / IISS](https://github.com/CenterForPeaceAndSecurityStudies/rDMC/tree/b680b9c0abc245bdeddd140d1f215ea60fdef1cd/data) pro roky 1982, 1998, 1999 a 2002. Rozdělení podle rolí, doplnění neúplných počtů a provozuschopnost jsou modelové odhady. U Ruska a Ukrajiny jde o orientační přepočet na počátek roku 2022. Historické počty mají různý rozsah. Například [přehled vojenské pomoci Ukrajině](https://efile.fara.gov/docs/7134-Informational-Materials-20230831-5.pdf#page=28) uvádí 858 tanků a 1 212 bojových vozidel pěchoty. [Širší srovnání včetně dalších složek](https://doi.org/10.1080/13518046.2025.2533634) uvádí přes 987 tanků na ukrajinské a 3 417 na ruské straně v jednotkách. Zkušební profil počítá s 850 a 2 900 tanky. Tyto profily nejsou úplnými ověřenými sestavami jednotlivých armád.
- Kargil modeluje indickou omezenou operaci v kašmírském pohraničí na mapě hry. Cílem je odlišit lokální operaci od širší války stejných států. Vstup nemodeluje přesnou linii kontroly ani konkrétní pořadí vpádu a protiútoku.
- U Falkland vymezuje oblast cíle ostrovní region. [Článek 6 Severoatlantické smlouvy](https://www.nato.int/cps/en/natohq/official_texts_17120.htm) vylučuje tuto oblast z automatického závazku. Katalog zatím eviduje tuto doloženou výluku. Územní rozsah ostatních smluv zůstává neúplný. Volná politická rozhodnutí zůstávají možná.
- U Iráku začíná invaze pozemní operací u Basry. Výchozí stav vyčleňuje z existujících formací nejvýše 110 tisíc amerických a 25 tisíc britských pozemních vojáků. Jde o předpoklad připravené intervence. [Zpráva CRS o počtech vojáků v Iráku](https://www.everycrsreport.com/reports/R40682.html) popisuje soustředění sil v Perském zálivu už od podzimu 2002. Počty ve zkušebním vstupu jsou orientační. Jejich skutečné nasazení, přísun dalších sil a výsledek řídí hra.
- Konflikt Etiopie a Eritreje již při otevření světa probíhá. Časové okno měří další vývoj od počátečního stavu. Ukrajinský scénář je odlišný od skutečného územního stavu po roce 2014.
- Pět hypotetických konfliktů používá vojenské podmínky roku 2000. Ve světové válce zahajují útok Rusko, Čína, KLDR, Indie, Brazílie, Írán, Mexiko, Egypt a JAR. Na obranné straně jsou USA, Polsko, Jižní Korea, Japonsko, Austrálie a Argentina. Další závazky vznikají za běhu.
- Technologická kompatibilita je spojitá aproximace, bez evidence konkrétních ráží, výrobců a sériových čísel. Jednotlivé druhy nábojů uvnitř jedné třídy se nerozlišují. Lhůty, míra opotřebení a koeficienty výcviku jsou parametry hry. Národní objednávky se vztahují na náhrady základního pozemního parku. Lodní programy a nové nákupy používají své stávající lhůty.

## Opakování

Z kořene repozitáře po sestavení Release lze spustit celou sérii nebo rozdělit rozsah semen mezi procesy. Každý pokus vytváří samostatný svět, po nastavení vstupů volá denní krok `WorldEngine.Advance(world, true)` a nevnucuje další události. Poslední argument 0 volí předem stanovené délky. Výsledek se zapisuje po jednom řádku JSON za pokus.

```sh
dotnet build src/WorldSim.Cli -c Release
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll campaign-trials data/scenarios/00-world.json all 100 30 0 > trials.jsonl
python3 scripts/campaign-trials.py trials.jsonl
```

[Vyhodnocení](campaign-trials.csv) zahrnuje i případy bez pozemního kontaktu a předčasný mír. Vojenská úmrtí jsou všechna úmrtí v účtu zvoleného konfliktu, včetně námořních a leteckých ztrát. Civilní úmrtí mají vlastní sloupec. P10 a P90 vymezují prostředních 80 % výsledků, nikoli interval jistoty skutečného počtu úmrtí. Vrchol nasazení a vrchol účasti na frontách s kontaktem se počítají zvlášť. Přímá odchylka od [historické reference](ground-reference.csv) se uvádí jen u shodné délky a stejné definice obětí.

## Výsledky měření

V pilotu se semenem 17 se před doladěním na jedinou omezenou pohraniční operaci soustředilo příliš mnoho sil, obranná dohoda se aktivovala i mimo svou působnost a invaze začínala bez připravených vojsk. Stejné semeno po úpravě ukázalo tyto změny.

| Scénář | Ukazatel | První pilot | Po úpravě |
|---|---|---:|---:|
| Kargil | Vrchol počtu přímo bojujících | 34 454 | 15 778 |
| Kargil | Vojenská úmrtí | 2 390 | 992 |
| Falklandy | Dny námořního střetu | 4 | 24 |
| Falklandy | Vojenská úmrtí | 72 | 175 |
| Irák | Dny pozemního střetu | 0 | 15 |
| Irák | Vojenská úmrtí | 12 | 1 999 |

### Samostatná série po doladění

Třicet semen 100 až 129 na každý scénář dalo 300 běhů a 23 520 denních kroků celého světa. Tabulka uvádí mediány. Poslední sloupec počítá běhy bez oboustranného pozemního kontaktu. Fronty jsou současná maxima za každý běh. Do série se nepočítá pilot ani delší ověření.

| Konflikt | Dní | Vojenská úmrtí | P10 až P90 | Civilní úmrtí | Dní v kontaktu | Vrchol v boji | Fronty | Bez kontaktu |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Kargil | 71 | 1 418,5 | 777,6 až 2 598,6 | 543,5 | 51 | 16 939 | 1 | 0 |
| Falklandy | 83 | 311,5 | 120,8 až 384,8 | 0 | 23 | 3 702 | 1 | 0 |
| Irák | 45 | 1 911 | 1 491,8 až 2 341,5 | 88 | 15 | 36 370 | 1 | 0 |
| Etiopie – Eritrea | 90 | 889 | 622 až 1 228,3 | 24 | 48 | 32 930 | 1 | 0 |
| Rusko – Ukrajina | 90 | 12 106 | 9 296,8 až 15 581,2 | 1 847 | 81 | 124 457 | 2 | 0 |
| Indie – Pákistán | 90 | 2 829 | 1 658 až 5 424 | 629,5 | 77 | 35 344 | 1 | 0 |
| Čína – Tchaj-wan | 90 | 5 598 | 3 328,2 až 9 486,3 | 1 620,5 | 77 | 36 876 | 1 | 0 |
| KLDR – Jižní Korea | 90 | 2 604,5 | 729,7 až 4 636,3 | 1 206 | 57 | 62 078 | 2 | 0 |
| Rusko a Čína – USA | 90 | 3 192 | 1 777,4 až 5 170,4 | 2 294 | 46 | 45 859,5 | 2 | 4 |
| Světová válka | 45 | 1 055,5 | 619,2 až 1 563,4 | 3 578,5 | 8 | 49 091 | 3 | 0 |

- Kargil má proti 1 172 vojenským úmrtím odchylku 21 %. Medián nejvyššího počtu vojáků v přímém boji je 16 939. U osob nasazených na frontě je tento medián 173 654. Rozdíl mezi nasazením a kontaktem je stále velký.
- Falklandy mají proti 1 001 úmrtím odchylku -68,9 %. Počet potopených lodí má medián 1. Mimořádné ztráty posádek jednotlivých lodí proto zasluhují samostatnou kontrolu.
- Irák má proti 7 173 úmrtím odchylku -73,4 %. Přesně 15 dní kontaktu vyšlo ve všech 30 bězích, což ukazuje na příliš pravidelné načasování. Než se zvýší míra ztrát, je potřeba prověřit dostupnost obránců a příchod dalších formací.
- Kontroly denních zůstatků těžké munice, nezápornosti a vztahu bojujících k nasazeným nenašly v hlavní sérii ani delších bězích žádné porušení. To samo o sobě nepotvrzuje historickou přesnost.

### Delší pozorování

Každá z následujících variant používá semena 100, 110 a 120. Všech devět pokusů pokračovalo do konce okna i při dřívějším míru. Celkem přidaly 6 414 světových dní. Ve dvou případech se počet států v průběhu hry změnil ze 198 na 199.

| Scénář | Dní | Medián vojenských úmrtí | Medián civilních úmrtí | Výsledek |
|---|---:|---:|---:|---|
| Etiopie – Eritrea | 952 | 948 | 26 | Mír od 1. července do 26. srpna prvního roku |
| Rusko – Ukrajina | 1 096 | 12 963 | 2 026 | Mír od 29. dubna do 3. června prvního roku |
| Světová válka | 90 | 8 895 | 11 207 | Bez míru, v jednotlivých bězích nejvýše 12, 12 a 14 souběžných front |

Skutečná válka Etiopie a Eritreje má v COW za celé období 120 tisíc vojenských úmrtí. Hra přebírá konflikt již v průběhu. U Ukrajiny eviduje použitý výřez UCDP celkem 242 368 úmrtí obou kategorií v letech 2022 až 2024. V simulaci je medián jejich součtu 14 989. Rozdíly jsou výrazné i vzhledem k odlišným počátečním podmínkám. Výsledky nepodporují jednotné zvýšení smrtivosti napříč válkami. Největší nejistotou je délka válek a rozsah skutečného kontaktu.

Delší varianty lze zopakovat samostatně.

```sh
for seed in 100 110 120
do
  for trial in horn:952 ukraine:1096 world:90
  do
    dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll campaign-trials data/scenarios/00-world.json "${trial%:*}" "$seed" 1 "${trial#*:}"
  done
done
```
