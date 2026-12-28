# Jaderná politika a munice ve World 2000

World 2000 začíná s veřejnými závazky platnými k 1. lednu 2000 a [odhady počtu hlavic za rok 1999](warhead-estimates.md). Po začátku hry může stejná vláda své závazky dodržet i porušit. Nástupnická vláda posuzuje vlastní politiku. Rozdělení zásob mezi regiony, lhůty, pravděpodobnosti a následky jsou parametry simulace.

## Historické podklady

| Údaj | Pramen | Použití |
|---|---|---|
| Veřejná politika Číny | [OSN, NPT/CONF.1995/26, prohlášení z 5. dubna 1995, odst. 1](https://digitallibrary.un.org/record/188020/files/NPT_CONF.1995_26-EN.pdf#page=2) | Doložený závazek nepoužít zbraně jako první. Datum je dnem citovaného prohlášení. |
| Veřejná politika Indie | [OSN, CD/PV.801, str. 5, prohlášení v parlamentu 4. srpna 1998](https://digitallibrary.un.org/record/260408/files/CD_PV.801-EN.pdf#page=5) | Stejný typ politického závazku. Diplomatické prohlášení a členství v NPT se vedou samostatně. |
| Konzultace a odstrašení | [Strategická koncepce NATO z roku 1999, odst. 64](https://www.nato.int/en/about-us/official-texts-and-resources/official-texts/1999/04/24/the-alliances-strategic-concept-1999) | Podklad k rozlišení politické záruky, odstrašení a rozhodnutí vlády. |
| Humanitární následky | [Mezinárodní výbor Červeného kříže](https://www.icrc.org/en/article/faq-nuclear-weapons) | Oddělené dopady na zdraví, schopnost poskytovat péči, vysídlení a dlouhodobou obnovu. |
| Zemědělství a mezinárodní přenos škod | [Xia a kol., Nature Food, 2022](https://www.nature.com/articles/s43016-022-00573-0) | Pozdější studie zdůvodňuje směr a zpoždění vlivu na výrobu jídla. Do hry se nepřebírají její scénáře útoků ani odhady obětí. |

V [katalogu](../../data/catalogs/world-2000-profile.json) má každý veřejný závazek datum a identifikátor zdroje. Chybějící záznam znamená, že takový závazek nemáme v katalogu doložený. O přidělení výchozích zásob rozhoduje samostatný odhad pro daný stát. Veřejná nejednoznačnost zůstává součástí diplomatického hodnocení i u státu s vlastními hlavicemi. Civilní energetika ani členství v alianci zásoby nevytvoří.

## Evidence hlavic

Osm států začíná celkem s 24 881 hlavicemi. Hra vynechá neobydlená území, která mají v atlasu technickou hodnotu jednoho obyvatele. Pokud má stát přímo spravované obydlené regiony, vybírá pouze z nich. U země s odhadem `N` hlavic a `R` způsobilými regiony vybere hra `min(R, 12, ⌈log₂(N + 1)⌉)` regionů. Pořadí určí počáteční hodnota generátoru náhody, datum začátku a identifikátor regionu. Každý vybraný region dostane na začátku jednu hlavici. Zbytek hra rozdělí podle vylosovaných vah jednotlivých regionů. Zaokrouhluje průběžný součet, aby celkový počet zůstal přesný. Stejný scénář se stejnou počáteční hodnotou dává shodné rozmístění. Po načtení už se rozmístění nepřepočítává.

Každý region vede součty dostupných, zajištěných a zničených hlavic. Stát uchovává také počty použitých a vyřazených kusů. Při každé změně musí platit dvě rovnosti.

- Současná zásoba = dostupné + zajištěné hlavice ve všech regionech.
- Výchozí odhad = současná zásoba + použité + vyřazené + zničené + dřívější ztráty bez známého regionu.

**Poškození skladu.** V oblasti bojů může letectvo zaznamenat sklad i bez polních zásob. Protistrana dostane stejné hlášení jako u běžného skladu. Obsah nezvyšuje prioritu. Hra kontroluje shodu vlastníka a regionu s potvrzeným zásahem. Záměna, minutí, zásah konvoje ani ztráta munice jinde sklad nepoškodí.

Při potvrzeném konvenčním zásahu skladu má simulace tři možné výsledky. V 18 % případů dojde ke zničení části zásoby, v 17 % k dočasnému zajištění a ve zbývajících 65 % zásoba zůstane beze změny. Změna se týká 2–15 % místní zásoby po zaokrouhlení nahoru na celé kusy. Zajistit lze jen dostupné hlavice. I zajištěné hlavice mohou být zničeny. Zásah skladu sám nevyvolá jadernou explozi.

Při potvrzeném jaderném zásahu regionu se rovněž odečte část jeho zásoby. Při souběhu několika rozhodnutí vlád se nejprve zaúčtují všechny použité hlavice a teprve poté škody na zbývajících zásobách. V každém skladu se škoda započítá nejvýše jednou za den.

**Kontrola území.** Při okupaci, sporu o kontrolu, přechodu pod cizí správu či osamostatnění regionu se všechny jeho zbývající hlavice zajistí. Zůstanou v evidenci původního vlastníka. Ten je nemůže použít ani vyřadit a nový správce je nezíská. Po obnovení kontroly začíná běžet nová lhůta. Zajištěné kusy lze uvolnit při měsíčním přezkumu nejdříve po 90 dnech, v míru a s oprávněnou vládou. Další zásah se škodou v daném skladu lhůtu obnoví.

**Starší hry.** Původních šest stejných dílů představuje celý výchozí odhad země. Při prvním načtení se převádějí podíly dostupných, zajištěných, ztracených, vyřazených a použitých hlavic. Zaokrouhlují se postupné součty, takže zůstane zachován celkový počet. Historické ztráty bez údaje o regionu se objeví pouze v přehledu státu. Pokud dříve zemi chyběla celá doktrína, získá počáteční stav podle katalogu.

## Rozhodování vlády

- **Závazek.** Stát s doloženým příslibem začíná s důvěryhodností 92 ze 100. Vliv závazku na zdrženlivost zůstává konečný i při hodnotě 100. Index se přibližuje hodnocení institucí, zahraničních záruk, války a dřívějšího porušení. Při odpovědi na potvrzený zásah se závazek o prvním použití neuplatňuje.
- **Změna režimu.** Rozhoduje změna politického uspořádání, zdroje moci či počátku režimu. Výměna kabinetu sama závazek neruší. Při prvním doplnění záznamu vlády hra porovná zřízení se stejným výchozím stavem jako politický kalendář. Změnu režimu vláda vyhodnotí jednou i mimo měsíční uzávěrku. Může závazek potvrdit, odvolat nebo zahájit veřejný přezkum. Během přezkumu zůstává v platnosti se sníženou důvěryhodností. Uzavření běžného přezkumu vyžaduje alespoň 90 dní a vládu s mandátem. Nový režim může učinit vlastní rozhodnutí. V míru lze závazek také nově přijmout. Poslední veřejné rozhodnutí a datum změny režimu zůstávají uloženy i po vyřazení starších zpráv z přehledu.
- **Porušení.** Pokus o první použití při platném závazku se projeví v historii i při úplném zachycení. Následuje přezkum, propad důvěryhodnosti, další zhoršení vztahů, pokles podpory vlády a oslabení záruk. Odvolání před krizí a porušení jsou různé události.
- **Odzbrojení.** Kontroly vyžadují trvající dohodu, podporu veřejnosti, mír, platný příslib bez probíhajícího přezkumu a aktivní podporu vlády. Po 36 souvislých měsících se vyřadí 5 % výchozího počtu hlavic. Výsledek se zaokrouhlí nahoru a omezí na počet kusů pod kontrolou státu. Přednost mají zajištěné hlavice. Při přerušení začíná další období od nuly. Zajištěná zásoba vyžaduje údržbu. Vyřazené kusy se už do provozu nevracejí.
- **Krize.** Při okupaci se hodnotí podíl obyvatelstva regionů podle výchozích vah a současné svrchovanosti. Vážnost zvyšuje ohrožení státní správy. Započtou se pouze přímí účastníci konkrétní mezistátní války. Příměří pro celou válku či zastavení všech bojů jednání ukončuje. Návrat k míru postupně snižuje pohotovost.
- **Rozhodnutí.** Při nejvyšší pohotovosti a trvajícím kritickém ohrožení potřebuje oprávněná vláda tři dny jednání. Každé nepřerušené kritické jednání má jediné rozhodnutí. Zdrženlivost podporují civilní kontrola, důvěryhodné záruky, riziko odpovědi, jednání o příměří, obavy veřejnosti a zkušenost s následky. Obě vlády vyhodnocují tentýž počáteční stav. Při souběhu lze rezervu jednoho státu v daný den použít jen jednou.
- **Odpověď.** Pouze potvrzený zásah otevírá protistraně vlastní jednání ve stejné válce. Časové okno činí 21 dní, společný limit jsou čtyři rozhodnutí vedoucí k pokusu za válku. Každé má vlastní podmínky, příčinu a výsledek. U zdrojové události zůstává datum uzavření rozhodnutí o odpovědi. Po odmítnutí odvety se stejný zásah znovu neposuzuje ani po snížení pohotovosti, obnovení hry či skončení příměří. Nový potvrzený zásah je samostatná událost.

## Co znamená výsledek

Při rozhodnutí se ověřuje dostupnost služby včetně připravenosti a personálu. Hra rozlišuje bombardér, balistickou střelu a střelu z ponorky. U pozemní složky se společně vykázaný personál opírá o financovanou připravenou pozemní armádu. Toto zjednodušení nahrazuje chybějící samostatnou evidenci strategické složky. Proti letadlům se posuzuje letecká a protivzdušná obrana, proti střelám dostupná protiraketová obrana. Ochrana se vyhodnotí souhrnně na úrovni země. Jeden pokus spotřebuje jednu až tři dostupné hlavice. Jediné náhodné číslo určí počet zachycených hlavic z binomického rozdělení.

| Výsledek | Rezerva | Zdraví, území a trhy |
|---|---|---|
| Neověřená zpráva | Beze změny | Dočasná nejistota, konzultace a vyšší poptávka po péči. |
| Úplné zachycení | Odečtou se všechny použité hlavice. | Diplomatická reakce a krátký tržní otřes. Žádné škody na území. |
| Částečné zachycení | Stejné účtování. | Závažnost dopadu se počítá pouze z nezachycené části. |
| Potvrzený zásah | Stejné účtování. | Zásah má jednu z trojice závažností. Součet potvrzených událostí za 90 dní určuje místní až celosvětový rozsah. |

Po potvrzení se vybere hlášený region z území současného státu. Šrafování označuje správní celek. Při přiblížení od úrovně 5 ukáže vrstva **Jaderná situace** také souhrnné počty hlavic za jednotlivé regiony. Značka skladu zastupuje celý region. Simulace nepracuje se souřadnicemi skutečných zařízení, trasou střely ani fyzikálním rozsahem exploze. Všechny údaje popisují stav k datu pohledu.

První den vzniká nová zátěž pro evidenci úmrtí, zranění a vysídlení. Další měsíce se odděleně mění potřeba léčby, poškození infrastruktury a index kontaminace. Obnova zohledňuje fungování správy, skutečně poskytnutou pomoc a pokračující boje. Opakované události se skládají přes dosud nepoškozený podíl. Výpadek výroby, ztráta kapitálu a zdržení návratů jsou oddělené. Mezinárodní či celosvětový rozsah může vyvolat zpožděný pokles sklizně. Všechny výpadky se promítají do stejné jednotky jídla.

## Vlastnictví munice

Národní zásoby jednotlivých druhů se skládají z volné zásoby, zásoby v polních skladech a zboží přepravovaného vlastním silám. Přesun rezervuje množství v každé kategorii. Při nedostatku se o dostupný podíl dělí všechny požadavky. Vlastní přeprava nemění celkový stav. Dodávka spojenci při předání opouští účet dárce. Při doručení nebo vrácení se zachová členění nákladu.

Před prvním hlášením odpovídá náklad skladbě pozemních sil státu. Dál vychází z doložené techniky vlastní armády v oblasti. Letecká munice se přibaluje jen pro leteckou jednotku nebo při doložené účasti vlastních bojových letadel. Výzbroj spojence nemění druhy munice objednané pro vlastní jednotky.

Ráno sklad vydá dostupný příděl. Při denní uzávěrce se pro každý stát, oblast a druh munice porovná výdej se spotřebou při skutečných bojích. Jednotky vrátí nevyužitou část do stejného skladu. Ani přesun bez boje, ani zásoba pro další den se nepočítá jako střelba. Spotřeba v boji se z národního účtu odečte jednou, včetně munice čerpané mimo polní sklady. Zásah do skladu či přepravy představuje samostatný odpis podle vlastníka nákladu. Na mapě se sdružují pouze ztráty na shodném místě. U lodí bez známé pozice zůstává ztráta v účtu, ale chybí jí značka na mapě.

Starší uložení rozdělí dřívější souhrnnou zásobu konvenční munice mezi druhy v mezích národního zůstatku. Původní hlášení bez podrobností o zásahu si ponechávají historickou podobu. Obnovení hry nepřepisuje odvolaný závazek, neúčtuje zpětně ztráty a neopakuje uzavřené jednání.

## Vojenská logistika

### Sklady a doprava

Národní rezerva udává volné množství podle druhu munice. Na mapě je to souhrn státu bez přiřazení konkrétnímu skladu. Regionální a polní sklady naproti tomu vedou vlastní fyzický zůstatek. Celková zásoba se rovná součtu volné rezervy, skladů a nákladu na cestě. Převoz mezi sklady po vydání zmizí z původního skladu a do převzetí je pro jednotky nedostupný. Při částečné vykládce zůstane zbytek v přepravě.

Delší cesta, horší stav dopravní sítě a její poškození prodlužují převoz. Část společné přepravní kapacity má přednostně k dispozici civilní obyvatelstvo podle nedávného vysídlení a návratů. Při ztrátě příjemce se simuluje hledání bezpečného náhradního skladu s volnou kapacitou, návrat nebo čekání. Systém každou zásilku znovu posuzuje při denní uzávěrce. Při přesměrování zůstává totožnost zásilky zachována.

Při společném účtu pro přístav a přepravované jednotky se jejich podíl odhaduje podle počtu lidí na cestě. Tato munice se počítá do přepravy. Do ztrát při náletu nebo pádu skladu na souši vstupuje jen místní zásoba. Při vylodění přechází odpovídající díl s jednotkou.

Po zaplacení dopravy se ze zbývajícího rozpočtu hradí údržba, opravy a rozšiřování skladů. Nálet omezí využitelnou kapacitu. Nadlimitní zásoba zůstává fyzicky přítomná. Stáří se počítá váženým průměrem podle hmotnosti včetně stáří dopravené zásilky. Špatný stav a stáří zpomalují výdej a při pravidelné kontrole mohou vést k odpisu části zásob. Dlouhé výpadky zásobování se projeví v boji, únavě i zotavení. Při obnově dodávek se zpoždění postupně snižuje.

### Evakuace a obsazení skladů

Pro evakuaci musí mít obránce funkční velení, spojení do vlastního zázemí a bezpečný cílový sklad. Hra vyloučí oblasti s další probíhající bitvou, spornou kontrolou nebo okupací. Číselné prahy a doby níže jsou parametry simulace.

- Obránce reaguje při nepřátelské kontrole 45 až necelých 80 % oblasti. Již od 30 % může rozhodnout průlom o 12 procentních bodů za den nebo tlak v předchozích třech dnech. Od 80 % je spojení odříznuté. Střet v omezeném prostoru ani staré hlášení nestačí.
- Po běžných dodávkách může volná přepravní kapacita převézt přebytek munice do sousedního skladu. Obránce ponechá zásobu pro další den podle dnešní spotřeby. Tentýž náklad se v jednom dni nepřekládá dál. Při trvající evakuaci sklad žádá jen doplnění aktuální spotřeby.
- Po potvrzení vojenské okupace rozhoduje připravenost obránce a délka varování. Ze tří dní před porážkou přispěje každý den s doloženým ohrožením třetinou hodnoty připravenosti. Při překvapení nebo výpadku velení se znehodnocení nezdaří.
- Zůstatek po bojích a náletech se rozdělí na množství zničené obráncem, kořist ke kontrole a opuštěný zbytek. Součet všech tří položek se rovná úbytku obránce. Zásilky na cestě do kořisti nepatří. Při podepsané kapitulaci mohou přejít místní zásoby na prohraném úseku fronty. Běžné uzavření míru takový převod nezpůsobí.
- Kontrola vyžaduje souvislé držení a funkční velení. Délka závisí na slučitelnosti a poškození skladu. Vítězi se připíše jen použitelná část podle volné kapacity pro příslušný druh munice. Po osvobození do 30 dnů může původní vlastník získat zpět dosud nepřevzaté zásoby. Zbylý materiál po uplynutí lhůty zmizí z evidence bez druhého odpisu.

### Kontrola nad hlavicemi

Hlavice se přepravují po celých kusech mezi existujícími sklady. Během cesty nejsou dostupné. Znehodnocení znamená trvalou ztrátu bez výbuchu. Obsazení skladu nedává vítězi přístup k hlavicím. O jejich zajištění rozhoduje také stav vlády a občanský konflikt v regionu. Ztráta kontroly zvyšuje mezinárodní napětí a může vyvolat krizi. Za příznivých diplomatických podmínek mohou následovat jednání, mezinárodní dohled a dohodnutý návrat. Po obnovení kontroly či převzetí zásilky se uplatní bezpečnostní přezkum po 90 dnech.

### Mapová vrstva

Při oddálení mají přednost souhrny a ohrožená místa. Přiblížení přidá regionální a polní sklady a spojnice zásilek s vyznačením průběhu cesty. Spojnice znázorňuje vztah mezi regiony. Detail rozlišuje fyzický stav, čekající zásoby a potvrzené změny za posledních sedm dní. Deník uchová závažné události i po zmizení značky z mapy.

## Jak ověřit chování

[Testy přepravy](../../tests/WorldSim.Tests/WorldIntegrationTests.DepotTransport.cs) ověřují přerušení cesty, přesměrování, návrat, vykládku po částech, uložení a mapovou bilanci. Další sady pokrývají [provoz skladů](../../tests/WorldSim.Tests/WorldIntegrationTests.DepotFacilities.cs), [kontrolu kořisti a osvobození](../../tests/WorldSim.Tests/WorldIntegrationTests.DepotSalvage.cs) a [mezinárodní dohled](../../tests/WorldSim.Tests/WorldIntegrationTests.WarheadControl.cs). Příkaz `war-series` denně porovnává pohyb zásob s příjmem a výdejem po zemích a druzích munice.

[Test převzetí regionu](../../tests/WorldSim.Tests/WorldIntegrationTests.DepotSecurity.cs) kontroluje oba druhy zásob při denní uzávěrce, výpadek spojení, překvapení, sporné území a trvání hlášení. Další testy ověřují [bilanci hlavic](../../tests/WorldSim.Tests/WorldIntegrationTests.NuclearEvacuation.cs) a [účtování běžné munice](../../tests/WorldSim.Tests/WorldIntegrationTests.DepotAmmunition.cs).

[Test politiky](../../tests/WorldSim.Tests/WorldIntegrationTests.Doctrines.cs) vychází z běžného světa po první uzávěrce. Nejprve ověřuje, že samotné doplnění vlád nezpůsobilo přezkum. Ve srovnávací větvi se změní zdroj moci v Číně a Indii. S počáteční hodnotou generátoru náhody 18 první vláda otevře přezkum a druhá příslib odvolá. Bez změny režimu zůstanou za jinak stejných podmínek oba závazky v platnosti. Tato hodnota umožňuje otestovat dva různé výsledky v jediném běhu.

[Test krize](../../tests/WorldSim.Tests/WorldIntegrationTests.Nuclear.cs) ověřuje také porušení při platném závazku, příměří a pokračování po načtení. [Testy následků](../../tests/WorldSim.Tests/WorldIntegrationTests.NuclearEffects.cs) rozlišují úplné a částečné zachycení, první zásah, opakované škody a obnovu. [Testy zásob](../../tests/WorldSim.Tests/WorldIntegrationTests.Ammunition.cs) ověřují oddělení druhů munice, výdeje, rezervace a ztráty.

[Testy hlavic](../../tests/WorldSim.Tests/WorldIntegrationTests.Warheads.cs) ověřují rozmístění, změnu výchozích odhadů, převod staršího uložení, trvalé ztráty a omezení přístupu za okupace. [Testy mapy](../../web/tests/warheads.spec.mjs) kontrolují vazbu mezi regionálními a národními údaji. Příkaz `war-series` denně kontroluje také shodu regionálních a celostátních součtů s výchozí zásobou.

[Testy regionálních skladů](../../tests/WorldSim.Tests/WorldIntegrationTests.WarheadContacts.cs) kontrolují také situaci, kdy v regionu není běžný sklad polní munice. Pokud region obsahuje obě zásoby, do seznamu se dostane jen jedno hlášení.

### Kontrola po zavedení hlavic

V běhu `war-series data/scenarios/00-world.json border 42` prošlo kontrolou všech 366 záznamů včetně výchozího dne. Celkové ztráty běžné munice činily 641,43 t. Samostatnou zkouškou prošel převod uložené hry ze sestavení `1af61ac`. Hra načtená k 16. únoru 2000 s počáteční hodnotou generátoru 42 pokračovala dalších 31 dní. Po opětovném uložení a načtení se kontrolní otisk světa shodoval s nepřerušeným během po dalších 15, 30 i 45 dnech.

Ve výchozím světě obsahoval výpis 63 regionů v poli `strategic.stores` celkem 5 011 bajtů nekomprimovaného JSON. Se všemi prázdnými poli o zásazích a blokaci by stejný výpis zabral 10 114 bajtů. Jde pouze o část odpovědi s regionálními zásobami.

## Dřívější měření před zavedením regionálních zásob hlavic

Čísla v následujících tabulkách byla zaznamenána v době, kdy se strategická rezerva vedla v šesti dílech. Slouží jako podklad pro srovnání s novějšími běhy.

### Jednoletá kontrola účetnictví

Po sestavení řešení v konfiguraci Release lze oba scénáře přehrát následujícími příkazy.

```sh
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll war-series data/scenarios/00-world.json border 42 > border.jsonl
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll war-series data/scenarios/00-world.json coalition 42 > coalition.jsonl
```

Každý běh zahrnuje 366 denních záznamů od 1. ledna do 31. prosince 2000 včetně výchozího stavu. Kontrola porovnává hlášení o ztrátách s odpisy vlastníka po jednotlivých druzích munice. Ověřuje součet kategorií nákladu, mez místního výdeje a to, že místní spotřeba nepřekračuje celostátní. Současně hlídá záporné stavy, překročení zásob rezervacemi, meze důvěryhodnosti a stav strategické rezervy.

| Scénář se stejnou počáteční hodnotou 42 | Dnů s odpisem | Munice zničená v celém světě | Porušení účetních podmínek | Potvrzené jaderné zásahy |
|---|---:|---:|---:|---:|
| Pohraniční válka (`border`) | 68 | 747,98 t | 0 | 0 |
| Dvě koalice (`coalition`) | 286 | 28 445,01 t | 0 | 0 |

Součty položky `ammunitionLost` zahrnují i souběžné války mimo zadaný konflikt. Běžná spotřeba v boji se do nich nezapočítává. Ve sledovaných bězích nebyl hlášen ani zachycený jaderný útok. Dva scénáře slouží ke kontrole účetnictví. Četnost vzácných politických rozhodnutí z nich nelze odhadnout.

### Pětileté srovnání

V běžném světě s hodnotou generátoru náhody 2000 proběhlo 1 827 dnů od 1. ledna 2000 do 1. ledna 2005. Srovnání se sestavením `bc09f03` používá stejnou populaci na začátku, 198 zemí a 3 470 regionů.

```sh
python3 scripts/world-validation.py --years 5 --seed 2000 --out .local/nuclear-audit --baseline docs/calibration/world-baseline-2004.csv
```

| Údaj z `audit.json` | Výchozí sestavení | Po změně |
|---|---:|---:|
| Vojenská úmrtí za pět let | 19 677 | 20 635 |
| Civilní úmrtí v evidenci konfliktů za pět let | 3 741 | 3 830 |
| Dny s bojovým kontaktem v etiopsko-eritrejské válce v roce 2000 | 307 | 307 |
| Dny s bojovým kontaktem ve druhé válce v Kongu v roce 2000 | 300 | 300 |
| Porušení kontrolovaných pravidel | 0 | 0 |

Při kontrole spotřeby je důležité porovnat i délku bojů. Pokud by se celý příděl odepisoval už při přesunu, zásoby by se vyčerpaly předčasně a změnil by se průběh konfliktu. Uvedené počty úmrtí jsou výsledkem jednoho běhu. Neurčují cílovou výši ztrát.

V obou bězích zůstala kontrola velkých meziročních změn bez nálezu. Mezi dílčími upozorněními v `domain-warnings.csv` přibyl rok 2002 pro regionální rozdíly ve vzdělání v Guineji-Bissau. Variační koeficient dosáhl 1,0012 při hranici 1. V letech 2003 a 2004 klesl na 0,8741 a 0,8865.

## Výkon a opakovatelnost

### Kontrola optimalizace zásobování

Sestavení `25b166d` už obsahovalo nové účtování munice. Sestavení `ad59fce` navíc vytváří sklad a frontu jeho zásilek v jediném kroku. K porovnání obou sestavení slouží následující příkaz. Proměnná `prior` odkazuje na `WorldSim.Cli.dll` sestavenou v režimu Release z `25b166d`.

```bash
python3 scripts/check-performance.py .local/check-depots \
  --cli src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll \
  --reference-cli "$prior" --cases control:100 coalition:100 \
  --workers 4 --checkpoint-every 1
```

V každém scénáři se shodlo 99 průběžných otisků a konečný stav. Souhlasily denní počty sil, záznamy tras i hlášení o frontách a operacích koalic. Při zátěži klesl celkový objem alokací za 100 dní o 58,1 MB. Menší objem alokací byl naměřen v 99 dnech ze 100. Špička rezidentní paměti se změnila o méně než 0,2 %. V samostatné kontrole sestavení `25b166d` se u obou scénářů shodovaly výsledky při jednom i čtyřech vláknech a po načtení hry ze 40. dne.

### Náklady celé změny

Ve čtyřech dvojicích běhů porovnáváme původní `bc09f03` a nové `ad59fce`. Do tohoto porovnání patří také změna průběhu bojů při nedostatku munice. Nová pravidla proto mohou vést k jinému stavu světa než u původního sestavení. V rámci každého sestavení se všechny čtyři konečné otisky pro stejný scénář shodovaly.

Každý průchod používá `profile-war data/scenarios/00-world.json`, režim `control` nebo `coalition`, hodnotu generátoru náhody 42 a 100 kroků. Funkce `paired_profiles` z [kontroly výkonu](../../scripts/check-performance.py) nechává dva procesy střídat se po jednotlivých krocích na čtyřech logických procesorech. V prvních dvou dvojicích startuje jako první původní sestavení, v dalších dvou nové. Celkový čas a alokace zahrnují všech 100 kroků včetně tří měsíčních uzávěrek. Denní medián vynechává uzávěrky a prvních sedm kroků. Časy pocházejí ze sdíleného cloudového počítače.

| Scénář | Pokus | Celkem (s) | Medián dne (ms) | Alokace (MB) |
|---|---:|---:|---:|---:|
| Běžný svět | 1 | 14,61 → 16,79 | 22,5 → 28,7 | 963,6 → 960,0 |
| Běžný svět | 2 | 12,70 → 12,85 | 20,8 → 24,5 | 964,3 → 963,8 |
| Běžný svět | 3 | 16,72 → 18,94 | 29,8 → 30,0 | 961,7 → 964,5 |
| Běžný svět | 4 | 15,07 → 15,63 | 27,2 → 23,3 | 963,4 → 964,4 |
| Běžný svět | Medián | 14,84 → 16,21 | 24,8 → 26,6 | 963,5 → 964,1 |
| Dvě koalice | 1 | 77,84 → 75,66 | 600,3 → 623,5 | 7 237,0 → 7 370,0 |
| Dvě koalice | 2 | 73,60 → 74,96 | 576,1 → 571,6 | 7 235,9 → 7 369,3 |
| Dvě koalice | 3 | 74,41 → 79,96 | 608,5 → 579,9 | 7 237,8 → 7 369,8 |
| Dvě koalice | 4 | 79,36 → 85,12 | 643,3 → 685,9 | 7 235,6 → 7 370,1 |
| Dvě koalice | Medián | 76,12 → 77,81 | 604,4 → 601,7 | 7 236,5 → 7 369,9 |

Medián celkového času za 100 dní vzrostl u běžného světa o 9,25 % a u koalic o 2,22 %. Medián celkového objemu alokací se změnil o +0,06 % a +1,84 %. Alokace zahrnují i později uvolněnou paměť. Medián špičky rezidentní paměti se změnil o −1,63 % a +0,09 %. Během pokusů kolísaly zejména časy jednotlivých uzávěrek. Z těchto měření nelze vyvozovat stejné rozdíly na jiných počítačích.

### Běžný svět po celý rok

Krátký běh zahrnuje jen tři měsíční uzávěrky. Pro srovnání s delší hrou jsme stejným postupem vystřídali pořadí spouštění v dalších dvou dvojicích po 366 krocích. Oba roční běhy každého sestavení skončily se shodným otiskem. Sloupec P95 udává dobu, do které skončilo 95 % běžných denních kroků. Stejně jako medián dne vynechává prvních sedm kroků a měsíční uzávěrky.

| Pokus | Celkem (s) | Medián dne (ms) | P95 dne (ms) | Alokace (MB) |
|---|---:|---:|---:|---:|
| 1 | 33,37 → 31,52 | 13,5 → 12,5 | 78,0 → 109,6 | 3 505,1 → 3 518,0 |
| 2 | 30,89 → 31,25 | 13,8 → 14,1 | 100,8 → 73,0 | 3 509,9 → 3 517,0 |

Celý rok trval při prvním pokusu o 5,53 % kratší dobu, při druhém o 1,20 % delší. Oba pokusy zaznamenaly mírně vyšší alokace, o 0,37 % a 0,20 %. Rozdíly v časech jednotlivých dní měly při opakování opačný směr.
