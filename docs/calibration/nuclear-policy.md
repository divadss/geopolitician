# Jaderná politika a munice ve World 2000

Výchozí stav vychází z veřejných dokumentů dostupných k 1. lednu 2000. Po začátku hry může stejná vláda své závazky dodržet i porušit. Nástupnická vláda posuzuje vlastní politiku. Časy, váhy, velikosti zásob a následky v dalších oddílech jsou parametry hry. Z těchto čísel nelze vyvozovat počty hlavic, možnosti obrany, pravděpodobnost války ani chování skutečných vlád.

## Historické podklady

| Údaj | Pramen | Použití |
|---|---|---|
| Veřejná politika Číny | [OSN, NPT/CONF.1995/26, prohlášení z 5. dubna 1995, odst. 1](https://digitallibrary.un.org/record/188020/files/NPT_CONF.1995_26-EN.pdf#page=2) | Doložený závazek nepoužít zbraně jako první. Datum je dnem citovaného prohlášení. |
| Veřejná politika Indie | [OSN, CD/PV.801, str. 5, prohlášení v parlamentu 4. srpna 1998](https://digitallibrary.un.org/record/260408/files/CD_PV.801-EN.pdf#page=5) | Stejný typ politického závazku. Diplomatické prohlášení a členství v NPT se vedou samostatně. |
| Konzultace a odstrašení | [Strategická koncepce NATO z roku 1999, odst. 64](https://www.nato.int/en/about-us/official-texts-and-resources/official-texts/1999/04/24/the-alliances-strategic-concept-1999) | Podklad k rozlišení politické záruky, odstrašení a rozhodnutí vlády. |
| Humanitární následky | [Mezinárodní výbor Červeného kříže](https://www.icrc.org/en/article/faq-nuclear-weapons) | Oddělené dopady na zdraví, schopnost poskytovat péči, vysídlení a dlouhodobou obnovu. |
| Zemědělství a mezinárodní přenos škod | [Xia a kol., Nature Food, 2022](https://www.nature.com/articles/s43016-022-00573-0) | Pozdější studie zdůvodňuje směr a zpoždění vlivu na výrobu jídla. Do hry se nepřebírají její scénáře útoků ani odhady obětí. |

V [katalogu](../../data/catalogs/world-2000-profile.json) má každý veřejný závazek datum a identifikátor zdroje. Chybějící záznam znamená, že takový závazek nemáme v katalogu doložený. Veřejná nejednoznačnost zůstává položkou v diplomatickém hodnocení. Sama zemi nepřiděluje rezervu. Všechny státy s vlastní deklarovanou nebo veřejně předvedenou kapacitou začínají se šesti abstraktními jednotkami. Jde o společné měřítko vyčerpání. Civilní energetika ani členství v alianci rezervu nevytvoří.

## Rozhodování vlády

- **Závazek.** Stát s doloženým příslibem začíná s důvěryhodností 92 ze 100. Vliv závazku na zdrženlivost zůstává konečný i při hodnotě 100. Index se přibližuje hodnocení institucí, zahraničních záruk, války a dřívějšího porušení. Při odpovědi na potvrzený zásah se závazek o prvním použití neuplatňuje.
- **Změna režimu.** Rozhoduje změna politického uspořádání, zdroje moci či počátku režimu. Výměna kabinetu sama závazek neruší. Při prvním doplnění záznamu vlády hra porovná zřízení se stejným výchozím stavem jako politický kalendář. Změnu režimu vláda vyhodnotí jednou i mimo měsíční uzávěrku. Může závazek potvrdit, odvolat nebo zahájit veřejný přezkum. Během přezkumu zůstává v platnosti se sníženou důvěryhodností. Uzavření běžného přezkumu vyžaduje alespoň 90 dní a vládu s mandátem. Nový režim může učinit vlastní rozhodnutí. V míru lze závazek také nově přijmout. Poslední veřejné rozhodnutí a datum změny režimu zůstávají uloženy i po vyřazení starších zpráv z přehledu.
- **Porušení.** Pokus o první použití při platném závazku se projeví v historii i při úplném zachycení. Následuje přezkum, propad důvěryhodnosti, další zhoršení vztahů, pokles podpory vlády a oslabení záruk. Odvolání před krizí a porušení jsou různé události.
- **Odzbrojení.** Kontroly vyžadují souběh trvající dohody, podpory veřejnosti, míru, platného příslibu a aktivní podpory vlády. Po 36 souvislých měsících lze vyřadit jednu jednotku. Při přerušení začíná další období od nuly. Zajištěná rezerva stojí peníze, vyřazená se už do provozu nevrací.
- **Krize.** Při okupaci se hodnotí podíl obyvatelstva regionů podle výchozích vah a současné svrchovanosti. Vážnost zvyšuje ohrožení státní správy. Započtou se pouze přímí účastníci konkrétní mezistátní války. Příměří pro celou válku či zastavení všech bojů jednání ukončuje. Návrat k míru postupně snižuje pohotovost.
- **Rozhodnutí.** Při nejvyšší pohotovosti a trvajícím kritickém ohrožení potřebuje oprávněná vláda tři dny jednání. Každé nepřerušené kritické jednání má jediné rozhodnutí. Zdrženlivost podporují civilní kontrola, důvěryhodné záruky, riziko odpovědi, jednání o příměří, obavy veřejnosti a zkušenost s následky. Obě vlády vyhodnocují tentýž počáteční stav. Při souběhu lze rezervu jednoho státu v daný den použít jen jednou.
- **Odpověď.** Pouze potvrzený zásah otevírá protistraně vlastní jednání ve stejné válce. Časové okno činí 21 dní, společný limit jsou čtyři rozhodnutí vedoucí k pokusu za válku. Každé má vlastní podmínky, příčinu a výsledek. U zdrojové události zůstává datum uzavření rozhodnutí o odpovědi. Po odmítnutí odvety se stejný zásah znovu neposuzuje ani po snížení pohotovosti, obnovení hry či skončení příměří. Nový potvrzený zásah je samostatná událost.

## Co znamená výsledek

Při rozhodnutí se ověřuje dostupnost služby včetně připravenosti a personálu. Hra rozlišuje bombardér, balistickou střelu a střelu z ponorky. U pozemní složky se společně vykázaný personál opírá o financovanou připravenou pozemní armádu. Toto zjednodušení nahrazuje chybějící samostatnou evidenci strategické složky. Proti letadlům se posuzuje letecká a protivzdušná obrana, proti střelám dostupná protiraketová obrana. Ochrana se vyhodnotí souhrnně na úrovni země. Jediné náhodné číslo určí počet zachycených herních jednotek z binomického rozdělení.

| Výsledek | Rezerva | Zdraví, území a trhy |
|---|---|---|
| Neověřená zpráva | Beze změny | Dočasná nejistota, konzultace a vyšší poptávka po péči. |
| Úplné zachycení | Odečtou se všechny použité jednotky. | Diplomatická reakce a krátký tržní otřes. Žádné škody na území. |
| Částečné zachycení | Stejné účtování. | Závažnost dopadu se počítá pouze z nezachycené části. |
| Potvrzený zásah | Stejné účtování. | Zásah má jednu z trojice závažností. Součet potvrzených událostí za 90 dní určuje místní až celosvětový rozsah. |

Po potvrzení se vybere hlášený region z území současného státu. Šrafování označuje správní celek. Mapa nezobrazuje souřadnice zbraní, místa skladování, trasy střel ani fyzikální rozsah exploze. Všechny údaje popisují stav k datu pohledu.

První den vzniká nová zátěž pro evidenci úmrtí, zranění a vysídlení. Další měsíce se odděleně mění potřeba léčby, poškození infrastruktury a index kontaminace. Obnova zohledňuje fungování správy, skutečně poskytnutou pomoc a pokračující boje. Opakované události se skládají přes dosud nepoškozený podíl. Výpadek výroby, ztráta kapitálu a zdržení návratů jsou oddělené. Mezinárodní či celosvětový rozsah může vyvolat zpožděný pokles sklizně. Všechny výpadky se promítají do stejné jednotky jídla.

## Vlastnictví munice

Národní zásoby jednotlivých druhů se skládají z volné zásoby, zásoby v polních skladech a zboží přepravovaného vlastním silám. Přesun rezervuje množství v každé kategorii. Při nedostatku se o dostupný podíl dělí všechny požadavky. Vlastní přeprava nemění celkový stav. Dodávka spojenci při předání opouští účet dárce. Při doručení nebo vrácení se zachová členění nákladu.

Před prvním hlášením odpovídá náklad skladbě pozemních sil státu. Dál vychází z doložené techniky vlastní armády v oblasti. Letecká munice se přibaluje jen pro leteckou jednotku nebo při doložené účasti vlastních bojových letadel. Výzbroj spojence nemění druhy munice objednané pro vlastní jednotky.

Ráno sklad vydá dostupný příděl. Při denní uzávěrce se pro každý stát, oblast a druh munice porovná výdej se spotřebou při skutečných bojích. Jednotky vrátí nevyužitou část do stejného skladu. Ani přesun bez boje, ani zásoba pro další den se nepočítá jako střelba. Spotřeba v boji se z národního účtu odečte jednou, včetně munice čerpané mimo polní sklady. Zásah do skladu či přepravy představuje samostatný odpis podle vlastníka nákladu. Na mapě se sdružují pouze ztráty na shodném místě. U lodí bez známé pozice zůstává ztráta v účtu, ale chybí jí značka na mapě.

Potvrzená ztráta během narušení domácí logistiky může vyřadit jednu jednotku strategické rezervy do prověření. Při ohrožení státní správy může být ztráta trvalá. Hra přezkoumá zabezpečení nejvýše jednou za 90 dní. Při obnovení kontroly v míru se může vrátit jen prověřená jednotka. Samotné narušení nezpůsobí jadernou explozi.

Starší uložení doplní chybějící doktríny a klasifikují dřívější souhrnnou zásobu v mezích národního zůstatku. Původní hlášení bez podrobností o zásahu si ponechávají historickou podobu. Obnovení hry nepřepisuje odvolaný závazek, neúčtuje zpětně ztráty a neopakuje uzavřené jednání.

## Jak ověřit chování

[Test politiky](../../tests/WorldSim.Tests/WorldIntegrationTests.Doctrines.cs) vychází z běžného světa po první uzávěrce. Nejprve ověřuje, že samotné doplnění vlád nezpůsobilo přezkum. Ve srovnávací větvi se změní zdroj moci v Číně a Indii. S počáteční hodnotou generátoru náhody 18 první vláda otevře přezkum a druhá příslib odvolá. Bez změny režimu zůstanou za jinak stejných podmínek oba závazky v platnosti. Tato hodnota umožňuje otestovat dva různé výsledky v jediném běhu.

[Test krize](../../tests/WorldSim.Tests/WorldIntegrationTests.Nuclear.cs) ověřuje také porušení při platném závazku, příměří a pokračování po načtení. [Testy následků](../../tests/WorldSim.Tests/WorldIntegrationTests.NuclearEffects.cs) rozlišují úplné a částečné zachycení, první zásah, opakované škody a obnovu. [Testy zásob](../../tests/WorldSim.Tests/WorldIntegrationTests.Ammunition.cs) ověřují oddělení druhů munice, výdeje, rezervace a ztráty.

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
