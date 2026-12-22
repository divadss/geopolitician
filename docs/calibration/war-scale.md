# Rozsah války, ztráty a následky pro obyvatele

Navazuje na [předchozí sérii](campaign-continuation.md). Hra dál rozhoduje o přesunech a použití záloh sama. Čísla pro historické konflikty slouží k porovnání mimo hru. Vlastní bojový výpočet nedostává cílový počet obětí, historický rok konce války ani zvláštní násobitel pro konkrétní zemi.

## Změny v běžném kroku World 2000

| Body | Co se vyhodnocuje |
|---|---|
| 1–2 | Měsíční rozbor strategie rozlišuje deset překrývajících se charakteristik války. Územní válka může přejít do zákopových a opotřebovacích bojů. Ohrožení státu roste s podílem populace v ohrožených oblastech, invazí a úbytkem sil. Země může změnit cíl na vlastní přežití. |
| 3, 7–8 | Vyšší mobilizace a mimořádné výdaje vyžadují politické oprávnění. Převod investic na žold snižuje nákupy. Povolávání omezuje počet záloh, financování a civilní pracovní síla. Po výcviku nebo návratu z léčby lze obnovit ztracený pozemní útvar i bez jiného útvaru doma. Nově sestavená jednotka má nulovou bojovou zkušenost a nedostává bezplatnou techniku. |
| 4–6 | Z 8 100 společných hranic polygonů herní mapy se počítá délka v kilometrech. Dostupná hranice, hloubka regionu, terén, počasí a zakřivení linie určují využitelnou šířku. Zásobované fronty mohou časem pojmout víc vojáků. Na široké frontě vznikají až tři skupiny sektorů s vlastní místní převahou, tempem a obklíčením. Sdílejí regionální zásobování, výsledek a jedno vyúčtování ztrát. |
| 9–12 | Nesplněný významný cíl a ohrožení státu při reálné schopnosti pokračovat omezují ochotu uzavřít mír. Přetrvávající kontakt závisí i na zásobování obou stran. Obránce může připravit protiútok. Počet nových pokusů o stejný region nemá pevný strop. Potřebná doba na obnovu roste s počtem pokusů a vyčerpáním. Předchozí bitvy se nepřepisují. |
| 13–14 | Po čtrnácti dnech úplného odříznutí s nedostatkem munice a zásob, případně v uzavřené kapse, se může část vojáků vzdát. Zajetí snižuje skutečný počet přítomných vojáků. Do evidence vstupuje po běžných bojových ztrátách a nepodléhá výpočtu úmrtí raněných. U spojenců se rozděluje podle nasazených sil. |
| 15–16, 24 | Nedostatek zkušených velitelů je odvozen ze ztrát a rychlosti růstu armády. Snižuje efektivní výcvik. Nováčci ředí zkušenost útvaru. Politická mobilizace reaguje na ohrožení, intenzitu boje a míru politické soutěže. Při vysokých ztrátách může mít propaganda záporný účinek. |
| 17–19 | V dobytém regionu může zůstat posádka oddělená od skutečného oddílu. Odboj ji ohrožuje podle délky okupace, odporu, připravenosti a narušení správy. Pochodující kolony a stojící polní jednotky mají oddělená týdenní rizika. Ztráty se odečítají z konkrétního útvaru a přiřazují válce. |
| 20–23 | Přímý dopad průchozích leteckých a raketových úderů závisí na urbanizaci, opakování a ochraně. Plošné škody po pozemním boji omezuje zasažená část regionu. Potravinový deficit, oslabené zdravotnictví a nevyřízená péče mohou vyvolat hlad a epidemické úmrtí. Nepřímá úmrtí jsou už v běžných úmrtích obyvatel. Evidují se zvlášť u válek podle podílů regionální zátěže, včetně starších ukončených epizod. Součet počtů obyvatel se tím podruhé nesnižuje. |
| 25 | Menší ročníky ovlivní počet narozených za 20 až 39 let. Korekce slábne s přechodem na věkovou strukturu, která už výpadek obsahuje. |
| 26 | Srovnání odděluje délku kontaktu, průměrně nasazenou sílu a smrtnost. Krátká válka, dlouhá válka stejných zemí a geograficky vzdálená koaliční válka se hodnotí samostatně. |

Prahy, podíly, vliv propagandy a velitelů, velikost posádek, šířka pásma civilních škod i zdravotní koeficienty jsou modelové předpoklady. Délka hranice odpovídá rozlišení [mapy](../../web/public/maps/regions.geojson). Pokud oblast žádnou přístupnou společnou hranici nemá, šířka vychází z místního terénu a rozlohy. Změny pravomocí vlády, příměří a politická rozhodnutí dál omezují postup. U války probíhající při startu bez známého iniciátora se nevymýšlí nový útočný cíl.

## Opakování

```sh
node scripts/prepare-formation-network.mjs --borders-only
dotnet build src/WorldSim.Cli -c Release
python3 scripts/ground-calibration.py --quick --jobs 3 --out .local/scale --baseline docs/calibration/campaign-continuation-results.csv
python3 scripts/ground-calibration.py --joint-seeds 42 17 81 22 --jobs 2 --out .local/scale-joint --baseline docs/calibration/campaign-continuation-results.csv
python3 scripts/war-scale.py --out .local/scale/sensitivity.csv
python3 scripts/test-ground-calibration.py
```

[Historické záznamy](war-scale-reference.csv) lze zkontrolovat přidáním `--cow cesta/Inter-StateWarData_v4.0.csv` k poslednímu měření citlivosti. [Correlates of War 4.0](https://correlatesofwar.org/wp-content/uploads/Inter-StateWarData_v4.0.csv) používá vlastní intervaly. Sčítáme kladné hodnoty BatDeath všech účastníků a počítáme první i poslední den. Pro Ukrajinu, Gruzii a Karabach je v [přímém porovnání](ground-reference.csv) jiná definice, součet vojenských a přímých civilních obětí podle UCDP. Nepřímá úmrtí do něj nepatří.

### Co lze porovnat s válkami před rokem 2000

[Kontrola citlivosti](war-scale-sensitivity.csv) používá pět standardizovaných profilů se skutečnou funkcí denní bojové expozice a podílem smrtelných případů. Každý profil má dvě stejně silné strany po 15 000 vojáků v kontaktu. Mění se intenzita, počet hodin, délka kontaktu, opevnění, péče a palebná podpora. Profil je předpoklad. Historický počet padlých za den vydělený modelovou sazbou udává ekvivalentní počet současně bojujících při tomto profilu. Výpočet slouží k diagnóze potřebného rozsahu. Neurčuje skutečnou velikost historických armád. Zejména u námořních válek zahrnují historická čísla také ztráty mimo pozemní frontu.

Druhá fáze války ve Vietnamu, Korea a obě světové války mají pouze tuto kontrolu citlivosti. Svět 2000 nemá jejich dobové státy, výzbroj, koalice ani počáteční rozmístění. Pro vietnamský profil vychází přibližně 1,09 milionu současně bojujících, pro druhou světovou válku 4,08 milionu. Poloviční i dvojnásobná sazba v tabulce ukazují, jak výsledky závisí na předpokladech. Vztah nelze použít jako nezávislé ověření přesnosti historických počtů.

## Kalibrace na šestnácti párovaných bězích

[Souhrn](war-scale-results.csv) a [rozklad změn](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/war-scale-effects.csv) spojují tabulky `summary.csv` a `effects.csv` obou dávek. Jde o shodné dvojice zemí, počáteční hodnoty generátoru a časové horizonty jako v minulé sérii. Pro každý výsledek kontrolujeme měsíční součty, personální účast, zajaté, překryvy a součet úmrtí účastníků, pokud mají strategický záznam.

| Scénář | Dny pozemního střetu dříve → nyní | Vojenská úmrtí dříve → nyní | Zjištění |
|---|---:|---:|---|
| Indie a Pákistán, 71 dní | 58 → 58 | 1 118 → 1 199 | O 2,3 % výše než COW. Odchylka před změnami byla −4,6 %. |
| Indie a Pákistán, horizont 1 096 dní | 291 → 291 | 7 020 → 10 700 | Na konci boje tři samostatné skupiny sektorů v jednom regionu. |
| Rusko a Ukrajina | 205 → 312 | 11 796 → 26 182 | 1 958 přímých civilních úmrtí. Porovnatelný součet 28 140 je hluboko pod 242 368 v UCDP. |
| Irák a Írán | 219 → 219 | 4 067 → 4 881 | Mír 23. prosince 2000, dlouhá opotřebovací válka se nerozvinula. |
| Etiopie a Eritrea | 14 → 35 | 150 → 226 | Při startu už probíhá válka. Historické číslo zahrnuje i předchozí roky. |
| Itálie a Vatikán | 5 → 5 | 0 → 0 | Maximum 175 vojáků v přímém kontaktu. |

Při prvním měření vyšlo v krátkém indicko-pákistánském scénáři 1 014 nepřímých úmrtí. Rozšíření místního zásahu na celý region přeceňovalo výpadky péče. Po omezení plochy zásahu podle mapy, poškození a ohrožení obyvatel vyšlo 22 nepřímých a 92 přímých civilních úmrtí. Srovnatelný historický údaj pro nepřímá úmrtí zde nemáme. Dále jsme oddělili omezení pro zajaté při kapitulaci od vyúčtování skutečných ztrát posádek. Výsledky v tabulkách pocházejí až z opakované série po obou opravách.

U Ruska proti Ukrajině připadá z dodatečných 14 170 padlých v pozemních bojích přibližně 7 375 na délku kontaktu, 3 691 na množství nasazených sil a 3 104 na odlišnou sazbu při změně průběhu bojů. Rozklad je průměrem šesti pořadí postupné výměny faktorů. Globální parametr smrtnosti zůstal stejný.

### Rusko a Čína proti USA

V pěti variantách vzrostl medián vojenských úmrtí z 24 877 na 27 614, rozsah činil 22 470 až 32 511. Medián padlých v pozemních bojích se změnil z 1 843 na 1 833. V jedné variantě nebyl do 1 096. dne dohodnut mír.

Ve výchozím běhu se Čína přidala před prvním krokem a mír nastal 28. září 2002. Z 30 463 vojenských úmrtí připadlo 12 616 na Čínu, 10 984 na Rusko, 4 992 na USA a 1 871 na ostatní účastníky. Hlášeno bylo 49 796 raněných vojáků a 192 zajatých na pozemních frontách. Civilních úmrtí bylo 1 250 přímých a 1 827 nepřímých. Evidence pokračovala sedm dní po míru kvůli úmrtím na následky zranění.

Bojová činnost proběhla ve 433 dnech, pozemní kontakt ve 215. Obrana obstála na Severních Marianách i v polském Pomořsku. Námořnictvo vykázalo 20 118 mrtvých. Pozemní střety vedly ke 2 319 úmrtím. Členění podle složky a podle příčiny se může překrývat. Dlouhé úseky bez otevřené pozemní fronty zůstávají hlavní překážkou větší pozemní války.

### Meze výsledků

V [devíti přímých porovnáních](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/war-scale-comparison.csv) se absolutní logaritmická chyba zmenšila v sedmi případech, ve dvou se nezměnila. Geometrický průměr poměrů většího čísla k menšímu klesl z 31,65 na 25,82. To je stále velmi velká odchylka. Hlavní rozdíly pomáhá vysvětlit [porovnání nasazení](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/war-scale-strength.csv). U Falkland vysadila Británie 1 762 vojáků proti historickým 4 000, v Perském zálivu se do tohoto běhu nezapojily USA ani Británie. Simulace neobsahuje jejich historické výchozí koalice a soustředění sil. U Ruska proti Ukrajině vyšlo maximum ruských sil v prostoru konfliktu 137 063 proti orientačnímu rozmezí 150 až 190 tisíc při zahájení skutečné invaze.

V této sérii se zaznamenalo 99 vojenských úmrtí na pochodu. Ztráty okupačních posádek nevyšly ani v jednom běhu. [Samostatný test](../../tests/WorldSim.Tests/WorldIntegrationTests.CampaignScale.cs) se silným odporem ověřil úbytek ve skutečné posádce, shodu s národním personálním účtem, přiřazení konkrétní válce a ukončení rizika po stažení. Velikost těchto ztrát zatím nemá nezávislou historickou kalibraci.
