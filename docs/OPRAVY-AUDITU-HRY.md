# Opravy celkového auditu hry

Číslování navazuje na audit World 2000 z 13. prosince 2026. Hlavní scénář začíná s 198 zeměmi a územími a 3 470 regiony. Výsledky níže jsou ze simulace spuštěné od začátku. Změny pravidel nepřepisují uzavřené měsíce již uložených her.

## Srovnání s historickými řadami

Odchylka je absolutní rozdíl kumulativního růstu v procentních bodech. Každá země má stejnou váhu. Za velkou odchylku se zde považuje více než 2 body u populace a 15 bodů u HDP. V režimu s historickými vstupy se nejprve zprůměrují běhy se semeny 2000 a 2026 po zemích. Volný vývoj a dva poslední řádky používají semeno 2000. Územně nesrovnatelné země a chybějící údaje se vyřazují.

| Ukazatel | Běh | Období | Průměr | Medián | Velké odchylky |
| --- | --- | --- | ---: | ---: | ---: |
| Obyvatelstvo | Před opravami | 2000–2004 | 0,321 | 0,054 | 8 z 192 |
| Obyvatelstvo | Po opravách | 2000–2004 | 0,321 | 0,054 | 9 z 192 |
| Reálný HDP | Před opravami | 2000–2004 | 11,140 | 7,416 | 39 z 187 |
| Reálný HDP | Po opravách | 2000–2004 | 11,102 | 7,573 | 44 z 187 |
| Obyvatelstvo | Volný vývoj před úpravou | 2000–2004 | 2,289 | 1,344 | 65 z 192 |
| Obyvatelstvo | Volný vývoj po úpravě | 2000–2004 | 1,730 | 0,788 | 45 z 192 |
| Reálný HDP | Jedno semeno po úpravě | 2000–2004 | 11,060 | 7,633 | 43 z 187 |
| Reálný HDP | Jedno semeno po úpravě | 2005–2009 | 13,324 | 9,807 | 59 z 187 |

Největší zbývající odchylky HDP za první období vykazují Rovníková Guinea (109,3 bodu), Čad (57,5 bodu), Moldavsko (55,8 bodu), Myanmar (54,8 bodu), Sierra Leone (43,4 bodu). Model neobsahuje všechny nově otevřené provozy, poválečné obnovy a změny hospodářské politiky. Nemá předepsaný cílový růst jednotlivých zemí.

Volný vývoj vynechává pozdější roční řady porodnosti, úmrtnosti, čisté migrace a inflace. Ostatní zdroje a datované události zůstávají. Rozdíl oproti historickému režimu tedy nelze celý připsat migraci. Při dílčí kontrole před konečnou úpravou HDP měla simulace bez pozdějších údajů o migraci chybu 1,607 bodu a bez pozdějších údajů o porodnosti a úmrtnosti 0,648 bodu. Podrobnosti jsou v [popisu režimů](calibration/global.md).

### Výběr zemí

Rozdíl mezi simulovaným a historickým růstem v letech 2000–2004 je zde uveden se znaménkem v procentních bodech. Záporná odchylka znamená pomalejší růst než v historické řadě.

| Země | Obyvatelstvo | Reálný HDP |
| --- | ---: | ---: |
| Česko | +0,81 | −9,18 |
| Angola | −0,16 | −21,96 |
| Fidži | +0,09 | −2,69 |
| USA | +0,20 | −8,53 |
| Čína | −0,10 | −1,47 |
| Filipíny | +0,05 | +5,07 |

Počet zemí s odchylkou HDP nad 15 bodů se zvýšil z 39 na 44 i při mírně nižší průměrné chybě. Při kontrole účtů za rok 2004 vykázalo dluh nad 100 % HDP 25 zemí oproti dřívějším 22. Nedoplatky se objevily u 21 zemí oproti 18. V obou případech se změnil samotný výpočet financování a dluhu. Počty zemí nad těmito hranicemi samy o sobě neudávají chybu proti historii.

## Výsledky kontroly

Na konečné verzi prošlo všech 447 testů .NET. Žádný se nepřeskočil. Sestavení serveru i webu, kontrola typů a ESLint uspěly. Kontrola webu zahrnovala 11 vybraných testů Playwright. Dva po vypršení limitu prošly v samostatném opakování. Během úprav proběhl také desetiletý sektorový audit se 14 měsíčními kontrolami. Závěrečné porovnání HDP používá poslední desetiletý běh příkazu audit-all.

V desetiletém běhu, pětiletém běhu s jiným semenem i volném běhu uzavřel audit všechny kontrolované účty bez chyby. Jde o kontrolu vnitřní konzistence. Míru shody s historií uvádějí samostatně tabulky výše.

## Přehled oprav

| Č. | Oblast | Změna |
| ---: | --- | --- |
| 1 | Území | Profily nových států a regionů pracují s původním územím. Kontrola zahrnula 58 států a 151 regionů. |
| 2 | Volná místa | Zaplacená změna ovlivňuje nábor v poměru k pracovní síle. Zbývající účinek každý měsíc klesne na polovinu. |
| 3 | Volební mandáty | Přenosné hlasování rozděluje víc míst jedné straně podle kvóty a přenáší zbylé hlasy. Přenosy se aproximují na úrovni stran. |
| 4 | Podpora strany | Zvýšení i snížení se přenáší do volebních vah a zachovává součet podpory. Vyšší podpora nezaručuje zisk mandátu. |
| 5 | Pozastavený parlament | Běžné parlamentní rozhodování čeká na platný mandát. |
| 6 | Kupní síla | Příjmy domácností se přepočítávají na aktuální obyvatele a cenovou hladinu. |
| 7 | Diplomacie | Samotná společná hranice již neblokuje dohodu. Rozhoduje skutečné napětí, sankce a konflikt. |
| 8 | Migrace | Trasy zohledňují blízkost a diaspory. Výsledky při obrácení pořadí zemí se shodují pro všech 471 756 stěhování přes společný fond. |
| 9 | Veřejné služby | Po odečtení odhadované fixní režie závisí kapacita péče a škol na uhrazených provozních výdajích. |
| 10 | Obnova hry | SQLite ukládá revizi události a při obnově zahodí i pozdější změny stejného dne. |
| 11 | Elektřina | Oba směry regionálních toků podléhají stejnému kapacitnímu limitu. Přenosy uvnitř země mají nulové saldo. |
| 12 | Přeprava jídla | Námořní trasy vyžadují přístavní návaznost na obou koncích a respektují průchodnost přístavů. |
| 13 | Dluh vůči HDP | Přehledy a výpočet rozpočtu používají roční nominální HDP. Chybějící měsíce doplňuje označený odhad. |
| 14 | Pracovní statistiky | Po regionálním zásahu se národní pracovní síla a zaměstnanost přepočítají z regionů. |
| 15 | Archiv | Historie respektuje revizi prohlíženého snímku. U starších plateb se revize doplní z účtenek. |
| 16 | Živá mapa | Po změně stejného dne se aktualizuje mapa i u druhého pozorovatele. |
| 17 | Žebříčky | Graf přebírá vybraný ukazatel. U nedostupné řady se nenabízí zavádějící odkaz. Federace mají historii za srovnatelné období. |
| 18 | Priorita zpráv | Vyhlášení války má nejvyšší prioritu pro obě strany. Automatické pozastavení zůstává dostupné pouze správci. |
| 19 | Federace | Předsednictví a členství federace mají vlastní pravidla. Změna ekonomického bloku během jednání vyvolá nové posouzení. |
| 20 | Školství | Vstupní ročníky překlenou chybějící historii. Při stabilních podmínkách je počet zářijových přihlášek v letech 2000 a 2006 shodný. |
| 21 | Soudy a bezpečnost | Výkon vychází z reálného financování. Úplná indexace rozpočtu zachová kapacitu. |
| 22 | Smlouvy o elektřině | Platnost se odečítá i u výchozích smluv a zůstává sladěna s účtovanou cenou. |
| 23 | Energetické investice | Tempo výstavby vychází z uhrazené části investice, včetně zlomků měsíce. Nová kapacita je k dispozici až po uzávěrce. |
| 24 | Cizoměnové zadlužení | Jistina vedená souhrnně v USD se přeceňuje kurzem. Podíl cizí měny je odhad. |
| 25 | Měnový režim | Po uvolnění pevného kurzu se změna vztahuje i na devizové rezervy. |
| 26 | Přerušená platba | Prohlížeč uchová identifikátor pro účet a svět. Po návratu zkontroluje účtenku a při opakování použije tentýž požadavek. |
| 27 | Demografie | Volný běh a dva dílčí režimy umožňují oddělit vliv ročních vstupů. Po skončení řad se postupně uplatní odhad sazeb. |
| 28 | Reálný HDP | Vliv těžby závisí na skutečném dodatečném objemu. Model zohledňuje odchylku investic od výchozího podílu a rozlišuje obnovu po recesi od inflace. |
| 29 | Podniky | Samostatná a neformální činnost je v účtech oddělena od výkonu firem. |
| 30 | Ostrovní cestování | Vnitrostátní přeprava přes moře potřebuje místa a zahrnuje jízdné. Drobné spoje jsou odhadnuté z geografie. |
| 31 | Měsíční hlášení | Rozhraní odděluje odhad podle výdajů od potvrzeného přesunu a zobrazuje sledované období. |
| 32 | Civilní péče | Krizový plán zmírňuje výpadek jen u odpovídající dvojice zemí. Stejně silné souběžné výpadky získají nižší z úlev. |
| 33 | Původ údajů | Regionální detail vysvětluje původ HDP, vzdělání a kupní síly. Při změnách hranic se zachovávají původní zdroje. |
| 34 | České názvy | Federace a nově vzniklé státy používají vlastní název a identifikátor nezávisle na vlajce. |
| 35 | Jídlo | Regionální bilanční přehled a měsíční CSV oddělují fyzický nedostatek, neuspokojenou poptávku při dostupných zásobách a ztráty skladováním. |
| 36 | Přehled událostí | Deník slučuje běžnou migraci po zemích a měsících před stránkováním. Rozbalením lze získat podrobnosti. |
| 37 | Přírodní rizika | Sucho vyžaduje opakovaný nedostatek srážek a nízké zásoby vody. Seismická expozice vychází z USGS a GSHAP 1999. Rozsah škod zohledňuje místní služby. |
| 38 | Technologie | První milník závisí na specializaci, závislosti na dovozu energie a obchodním partnerovi. Další kroky mají vlastní předpoklady. |
| 39 | Dopad cel | Kontrolní přepočet mění obchodní omezení při shodných výchozích dopravních kapacitách a počtech obyvatel. |

## Předpoklady a meze

- **Uložené hry.** Schéma SQLite 6 uchovává revize událostí. Dřívější platby lze dohledat v účtenkách. U ostatních starých záznamů bez známé revize se používá revize 0. Účtenka patří konkrétnímu účtu a opakování požadavku využívá původní ID.
- **Veřejné služby.** Odhad fixních nákladů činí 20 % původní částky. Plán obnovy služeb je svázán s dvojicí zemí. Stejné datum různých událostí samo nezakládá nárok na úlevu.
- **Energetika.** Ve World 2000 se energetické projekty financují z uskutečněné nestátní tvorby kapitálu do podílu 35 %. Izolovaný výpočet samotné energetiky bez rozpočtů má plné financování. Podrobnosti uvádí [popis energetiky](ENERGY.md).
- **HDP.** Investice se porovnávají s výchozím podílem. Obnova nevyužité kapacity vyžaduje současně průměrný měsíční výstup za posledních dvanáct měsíců pod 94 % výchozí hodnoty a pokles proti stejnému měsíci předchozího roku. Závisí na zaměstnanosti, dostupné energii, vstupech a investicích. Její roční příspěvek má strop 5 %. Vstupní cyklus zohledňuje obnovený růst po propadu. Zvýšení těžební kapacity vyžaduje zásoby, financování a předchozí růst u čistého vývozce. Rozšíření nabíhá postupně během prvních dvanácti měsíců. Příspěvek k poptávce vychází z realizovaného dodatečného objemu. Koeficienty jsou odhady.
- **Jídlo.** Zkontrolováno 416 400 regionálních měsíčních bilancí za deset let. Maximální fyzická odchylka byla pod 0,0000001 jednotky. Na Filipínách činil v roce 2004 při semeni 2000 podíl fyzicky chybějícího jídla 4,89 % a odhad cenově nedostupného jídla 0,00 %. [Metoda skladování a účtování](ECONOMY.md) zachovává společnou jednotku.
- **Přírodní rizika a technologie.** [Pravidla M5](M5.md) uvádějí prahy a zdroje USGS a GSHAP. Seismická expozice představuje hrubý odhad. Seznam milníků v dříve uložených hrách se zachovává.

## Opakování měření

Spusťte z kořene repozitáře s .NET 11 a Pythonem 3. Pro soubor food.csv zvolte dosud nepoužité jméno. Příkaz validate-growth vyhodnotí také druhé období podle nezměněných pozorování v docs/calibration/global-observations.csv.

```bash
dotnet build src/WorldSim.Cli -c Release
cli=src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll
world=data/scenarios/00-world.json
dotnet "$cli" audit-all "$world" 3653 2000 --food-report food.csv > year10.json
dotnet "$cli" audit-all "$world" 1827 2026 > year5.json
dotnet "$cli" audit-all "$world" 1827 2000 --calibration free > free.json
python3 scripts/global-calibration.py year10.json year5.json
python3 scripts/global-calibration.py free.json
python3 scripts/validate-growth.py year10.json
dotnet run --file scripts/sector-audit.cs -- 120 > sector.jsonl
python3 scripts/validate-growth.py sector.jsonl
dotnet test --project tests/WorldSim.Tests -c Release
```
