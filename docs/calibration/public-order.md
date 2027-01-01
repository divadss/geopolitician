# Reakce na nepokoje ve World 2000

[Pokyny vlády](../PLAYER-STATES.md#reakce-na-nepokoje) se vyhodnocují při měsíční politické uzávěrce. V běžné hře se žádná krize nevkládá podle roku, země nebo historického výsledku.

## Kdy vláda jedná

- Celostátní protest má sílu alespoň 51 a organizovanost alespoň 36 ze 100. Vláda reaguje od třetího měsíce. Jednorázový pokyn nebo tlak alespoň 75 umožní dřívější reakci. Předčasné volby, demise a revoluce zůstávají podmíněné délkou mobilizace a situací institucí.
- Místní krize může začít při nepokojích alespoň 0,65 po dvou měsících nebo krátkodobým vyhrocením sporu. Pravděpodobnost závisí na napětí v regionu, občanském hnutí, korupci, legitimitě a politických svobodách. Jediný měsíční výběr za stát omezuje vliv počtu správních jednotek. Při vážení regionů hraje roli počet obyvatel, místní napětí a přítomnost organizovaného hnutí. Místní zásah sám nespouští celostátní demisi. Posuzuje se spravované území bez oblastí obsazených cizí mocností.
- Nasazení armády vyžaduje vážnou krizi a dostupné vojsko. Oprávnění vychází z vojenské vlády, nesvobodného režimu s omezenými občanskými právy nebo platného mimořádného režimu pro veřejný pořádek či občanský konflikt. Kontrola je společná pro všechny země. Jde o zjednodušení vnitrostátního práva.
- Vyjednávání a ústupky samy nevytvářejí zranění ani zadržení. Výsledek závisí na legitimitě a odolnosti institucí. Ústupky stojí vládu část politické podpory. Násilný zásah může protest krátkodobě utlumit i vyvolat další odpor.

## Účetnictví a čas

Počet přítomných obyvatel zahrnuje běžné demografické změny a migraci. Výpočet odděluje již zadržené a obyvatele čekající na ošetření. Úmrtí a zranění se připisují právě jednou do společné civilní bilance. Nevytvářejí bojové dny. Nová hlášení uvádějí měsíční přírůstky, vazba a paměť představují stav. Po změně mandátu se následky dál vyhodnocují.

Parametry jsou modelové předpoklady. V klidném měsíci zůstane ve vazbě polovina předchozího počtu po zaokrouhlení dolů. Paměť represí klesá o 1,5 % měsíčně a radikalizace o 6 %. Opakovaný zásah ovlivňuje jen zbývající část stupnice. Regionální paměť zvyšuje napětí a nespokojenost u místních hnutí, radikalizace zvyšuje protestní tlak a riziko pádu vlády. Současné omezení práce se uplatní na práci zbývající po započtení stávek. Investiční sankce po závažném incidentu trvají šest měsíců a působí přes existující rozhodování zahraničních investorů.

Rozsah zásahu má společnou náhodnou složku pro celou událost. Při celostátním protestu se rozdělí mezi zasažené oblasti. V malých regionech je počet účastníků omezen dostupnou populací, u velkých nemůže růst neomezeně s počtem obyvatel. Zranění i úmrtí vyžadují zvláštní vyhodnocení eskalace. Změny občanských práv a loajality po lokální události jsou slabší než po celostátní krizi.

## Dlouhodobá historická kalibrace

Použitý zdroj je [MMAD Repressive Actors Dataset](https://mmadatabase.org/get/) a jeho [kódovací příručka](https://mmadatabase.org/files/MMAD_Repressive_Actor_Codebook.pdf). Soubory zůstávají mimo repozitář a simulaci. Běžící hra nemá přístup ke srovnávací řadě. Jde o výběr protivládních protestů v autokraciích zachycených ve zpravodajství, pokrytí zemí se v čase mění. Výsledky nelze přepočítat na globální počty zásahů nebo obětí.

Porovnáváme **měsíce v jednotlivých zemích**, v nichž nastal alespoň jeden fyzický či smrtící zásah (kód 2 nebo 3). Samotná přítomnost nestačí. Armádu odlišujeme od pořádkové a militarizované policie. Společný vzorek tvoří 66 zemí. Jižní Súdán nemá po celé období samostatný protějšek. Rozhodnutí uzavřené 1. února přiřazujeme lednu. Časové okno 2003–2009 slouží pro srovnání s původním modelem, roky 2010–2012 sledujeme zvlášť.

- V jednotlivých zprávách vyžadujeme armádu a zásah v témže hlášení. Druhá varianta používá autory sloučené události, ve kterých mohou různé zprávy zmiňovat různé aktéry. Tyto dva postupy ukazují citlivost výsledku na způsob agregace.
- V měsících s armádou sčítáme spodní hranice uvedené u příslušných událostí. Nezapočítáváme oddělené policejní incidenty. Při společném zásahu nejsou následky přičitatelné pouze armádě. Údaje mohou zahrnovat i další účastníky. Číselné údaje o úmrtích jsou dostupné v 87 ze 192 měsíců, o zraněních ve 115. Chybějící údaje nepovažujeme za nuly. Mediány uvádíme pro kladné počty. Historické označení smrtícího zásahu a herní úmrtí jsou dvě různé aproximace závažnosti.
- U každého semene běží celý svět od 1. ledna 2000 po dnech bez ručního zásahu. První tři roky slouží k ustálení stavu. Skript odmítne neúplný vzorek, duplicitní měsíce, opakované semeno a uměle vyvolané protesty.

```sh
curl -fLO https://mmadatabase.org/files/mmad_ra_events.zip
curl -fLO https://mmadatabase.org/files/mmad_ra_eventreports.zip
for seed in 1701 4283 8137 9929; do
  dotnet run --no-build -c Release --project src/WorldSim.Cli -- unrest-audit data/scenarios/00-world.json "$seed" 156 > "history-$seed.csv"
done
python3 scripts/unrest-calibration.py --events mmad_ra_events.zip --reports mmad_ra_eventreports.zip --annual history-*.csv
```

Pro dílčí období přidat `--end 2009` nebo `--start 2010`. Zpracované archivy obsahovaly soubory CSV s kontrolními součty SHA-256 `2b0d5bbf70b6c9032847651a06e641c0ad0fdc28c464e0ed2add12b4e04e2d1e` (události) a `79fde78063c4d99dbc0a023a35c54cd86cbbd34d248b7275e47784adae1f3b01` (zprávy).

### Výsledky

Původní verze 6b11e80b dokončila tři běhy po 120 měsících. Ve společném období 2003–2009 zaznamenala v panelu po řadě 0, 0 a 1 měsíc s vojenským zásahem pro semena 1701, 4283 a 8137. Podmínka dlouhodobé mobilizace vyřazovala krátké spory a součin loajality s omezením práv snižoval četnost zásahů právě při nestabilitě státu. Upravený model vyhodnocuje místní krize odděleně, rozlišuje rozhodnutí vlády, přijetí rozkazu a násilnou eskalaci. Žádné semeno ani země nedostaly zvláštní pravidlo.

Čtyři finální světy dokončily po 156 měsících včetně kontroly obnovitelnosti. Každý zahrnuje 7 920 srovnávaných dvojic země a měsíc. Ve sloupcích s letopočty jsou počty měsíců s vojenským zásahem sečtené přes 66 zemí. Stejnou krizi trvající více měsíců započítáváme v každém měsíci zvlášť. Poslední dva sloupce se vztahují na celé desetiletí.

| Zdroj nebo semeno | 2003–2009 | 2010–2012 | Celkem 2003–2012 | Z toho v roce 2011 | Zasažené země | Měsíce se smrtícím zásahem |
|---|---:|---:|---:|---:|---:|---:|
| MMAD-RA, jednotlivé zprávy | 105 | 76 | 181 | 44 | 45 | 69 |
| MMAD-RA, sloučené události | 112 | 80 | 192 | 46 | 46 | 84 |
| 1701 | 111 | 52 | 163 | 11 | 35 | 49 |
| 4283 | 112 | 57 | 169 | 20 | 33 | 59 |
| 8137 | 104 | 48 | 152 | 19 | 36 | 47 |
| 9929 | 115 | 49 | 164 | 18 | 31 | 60 |

Průměr 162 za celé desetiletí je o 10,5 až 15,6 % nižší než oba historické ukazatele. Mimo rok 2011 vychází 145 oproti 137 až 146. Nejvyšší roční hodnota v jednotlivých světech byla 22, 21, 21 a 31 oproti 44 až 46 ve vzorku. Model tedy podhodnocuje rozsáhlé souběžné vlny a zasahuje v menším počtu různých zemí. Srovnání mimo rok 2011 je dodatečná kontrola citlivosti. Plošné zvýšení pravděpodobnosti by zhoršilo běžné roky. Historické datum nepokojů se v herním kódu nepoužívá.

| Semeno | Úmrtí | Zranění | Medián úmrtí | Medián zranění | Zatčení | Měsíce regionů se zákazem vycházení | Uvalení sankcí |
|---|---:|---:|---:|---:|---:|---:|---:|
| 1701 | 610 | 3 047 | 4 | 10,5 | 16 546 | 117 | 7 |
| 4283 | 435 | 2 205 | 3 | 10 | 14 313 | 122 | 10 |
| 8137 | 408 | 2 103 | 5 | 13 | 13 252 | 130 | 8 |
| 9929 | 961 | 3 813 | 6,5 | 15 | 16 431 | 156 | 9 |

Druhá tabulka zahrnuje jen měsíce s vojenskými zásahy v tomto panelu. Historické mediány při kladných počtech ve sloučených událostech byly 3,5 úmrtí a 9 zranění. V bězích bylo alespoň jedno úmrtí v 215 z 648 případů (33,2 %). Historický ukazatel smrtícího zásahu činí podle způsobu agregace 38,1 až 43,8 %. Velmi těžké následky jsou ve hře vzácnější. Zatčení, délku vazby, zákazy vycházení a sankce tento zdroj samostatně neověřuje.

### Co lze vyčíst z počtů obětí

V datech se opakují údaje o obětech. Například v Guineji jsou u 29. i 30. září 2009 uvedeny stejné hodnoty 150 zemřelých a 1 250 zraněných. [Human Rights Watch](https://www.hrw.org/news/2023/09/25/guineas-2009-stadium-massacre-trial) popisuje jednu mimořádně závažnou událost z 28. září. V případě [Andižanu](https://www.hrw.org/report/2008/05/11/saving-its-secrets/government-repression-andijan) se navíc rozcházejí počty uváděné státem a svědky. Hlášení z dalších dnů mohou popisovat dřívější úmrtí.

Za celé desetiletí představuje pět největších měsíčních součtů 75 % uvedených úmrtí a 71 % zranění. Skript proto vedle součtů vypisuje i variantu s nejvyšším jednotlivým údajem v každém měsíci a zemi. Ta sníží součet z 2 619 na 1 637 u úmrtí a z 8 841 na 7 019 u zranění. Může ovšem vynechat samostatné incidenty. Ani jeden součet nepředstavuje ověřený počet různých obětí. Pro kalibraci jsou důležité četnost zásahů, podíl měsíců s oběťmi, medián kladných počtů i citlivost součtu na extrémní události.

### Ověření běhu

Semeno 9929 původně nedokončilo listopad 2003. Při politickém incidentu vedlo preventivní vývozní omezení k opakované tvorbě stejného scénáře. Kontrola dynamických omezení nyní zahrnuje i preventivní opatření a zpracování incidentu už neopakuje výběr scénáře. Současný výskyt obou forem opatření pokrývá regresní test ve `WorldIntegrationTests.Prewar.cs`. Po opravě byly znovu spuštěny všechny čtyři světy. U tří dokončených původních průchodů se shodují celé výstupy auditu po úpravě modelu před opravou smyčky a po ní. U semene 9929 se shoduje všech 9 130 dříve dostupných řádků včetně hlavičky.

## Krátký zátěžový scénář

Spouštět z kořene repozitáře po sestavení CLI v režimu Release. Poslední nepovinný parametr označuje měsíc jednorázového zvýšení síly a organizovanosti protestů v testovací skupině.

```sh
for seed in 1701 8137; do
  dotnet run --no-build -c Release --project src/WorldSim.Cli -- unrest-audit data/scenarios/00-world.json "$seed" 36 > "baseline-$seed.csv"
  dotnet run --no-build -c Release --project src/WorldSim.Cli -- unrest-audit data/scenarios/00-world.json "$seed" 36 13 > "stress-$seed.csv"
done
```

Obě varianty používají denní krok celého světa. Zátěžová varianta ve 13. měsíci vybere podle tehdejších podmínek 12 demokracií a 12 nedemokratických zemí s armádou. Každá ze čtyř strategií připadne třem vládám z každé skupiny. Složení se mezi semeny může lišit. Příkaz kontroluje rozsahy, zánik zákazů, zaúčtování obětí a možnost obnovit svět. Měsíční reakce na pokračující krizi se započítávají opakovaně.

## Původní krátká zkouška ve verzi 6b11e80b

Všechny čtyři finální běhy dokončily 36 měsíčních uzávěrek se 198 zeměmi. Pro každé semeno se všech 2 376 řádků prvního roku mezi variantami shodovalo. Běžné běhy zahrnují celý svět. Zátěžové řádky zahrnují jen vybraných 24 zemí od vložení krize do konce běhu. Počet reakcí počítá měsíce s rozhodnutím vlády, takže dlouhý protest může mít více reakcí.

| Běh | Reakcí | Jednání | Ústupky | Policie | Armáda | Zatčení | Zranění | Úmrtí | Uvalení sankcí |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Běžný 1701 | 103 | 70 | 16 | 17 | 0 | 5 277 | 1 468 | 44 | 1 |
| Běžný 8137 | 97 | 68 | 13 | 16 | 0 | 3 708 | 352 | 6 | 0 |
| Zátěž 1701 | 95 | 40 | 20 | 33 | 2 | 6 096 | 697 | 9 | 1 |
| Zátěž 8137 | 102 | 40 | 13 | 44 | 5 | 20 543 | 4 435 | 211 | 4 |

V běžných bězích se vlády zabývaly protesty v 10 a 14 zemích. Při jednom pokusu o vojenský zásah armáda odmítla. V zátěžových skupinách armáda zasáhla sedmkrát, dvanáctkrát odmítla a ve 28 případech nebyly splněny podmínky nasazení. U všech reakcí založených na jednání a ústupcích byly přírůstky zatčení, zranění a úmrtí nulové.

První zátěžový průchod měl příliš plošné zákazy a opakované zásahy rychle vyčerpávaly stupnici. Po zpřísnění podmínek prodloužení, oddělení násilné eskalace a zmenšení přírůstků u vysokých hodnot klesl součet měsíců se zákazem za všechny regiony z 206 na 114 a z 231 na 102. U semene 8137 kleslo maximum paměti ze 100 na 54,65 a radikalizace ze 100 na 38,46. Před úpravou i po ní byly u každého semene stejné země a pokyny.

Dvě semena posloužila ke kontrole účtování a chování krajních stavů, ale nestačí k určení historické četnosti vzácných vojenských zásahů. Zátěžová skupina není náhodným vzorkem světové populace. Četnost obětí i délku zadržení je třeba posuzovat jako modelové předpoklady.
