# Námořní účty a přístavy ve World 2000

## Kde hledat výsledky

- V profilu země otevřete **Armáda → Námořnictvo**. U států se známým nebo odhadnutým námořním personálem je dostupný registr flotil. Rozbalením řádku získáte posledních 12 uzavřených měsíců.
- Na mapě zapněte **Civilní terminály** a vyberte kotvu. Přístav lze také vybrat v nabídce **Terminály** v profilu země nebo regionu. Provozní data se objeví po první měsíční uzávěrce.
- Historické lokality v atlasu si ponechávají původní pozorování. Odkaz na nejbližší modelový přístav do přibližně 250 km je geografická pomůcka. Může vést i přes hranici. Historický přístav a regionální terminál mohou představovat různé lokality.
- Uložené stavy zobrazují údaje dostupné k vybranému datu. Starší uložené hry získají nové účty při další uzávěrce. Historie se zpětně nedopočítává.

## Flotily a loděnice

Rozdělení je účetní. Výchozími údaji jsou počty osob a schválené rozpočty námořnictva ve scénáři. Registr seskupuje personál podle domovského regionu. Větší skupiny se dělí na nejvýše šest flotil po přibližně 10 000 lidech. Zbytek personálu bez domovské základny dostane samostatné označení. Každá položka má stálé ID, vlastní průměrné stáří a měsíční výdaje rozdělené podle podílu osob. Měsíční uzávěrka zaznamenává všechny polohy skupin z příslušného domovského regionu. Tabulka rozmístění v profilu země ukazuje samostatně základnu a aktuální polohu včetně plaveb mezi uzávěrkami.

Na mapě připadá jedna značka na zemi a obsazený námořní region. Počty letadlových lodí (CV) a ponorek vycházejí ze stejného regionálního rozdělení inventáře jako detail armády. Jednotlivé lodě se nesledují. Značka v přístavu je odhadem v pobřežní vodní buňce rastru 1°. Na moři ukazuje obsazený sektor. Průběh cesty mezi body znázorňuje vrstva přesunů. Samotný národní inventář bez posádky polohu neurčuje.

Generátor `scripts/prepare-formation-network.mjs` vychází z herního atlasu a katalogu civilní dopravy. Pro úzké průchody Rudého moře spojuje sousední vodní plochy přes mezery v rastru. Pro Antiguu a Barbudu, Barbados, DR Kongo, Ekvádor, Guyanu a Somálsko používá odhadovaný pobřežní region a nejbližší buňku spojenou s oceánem. Tyto regionální odhady vstupují i do kalibrace civilních přístavů.

Vrstva **Vodní oblasti** zahrnuje také dvě samostatné sítě. Kaspické moře má osm sektorů podle stejného rastru jako oceán a po jednom přístavním regionu v každé z pěti pobřežních zemí. Každé z pěti severoamerických Velkých jezer má vlastní sektor, jehož hranici i plochu určuje polygon v `lakes.geojson`. Spoje mezi jezery představují vodní cesty včetně průplavů. Hra v těchto sítích nepředpokládá přechod oceánských flotil ani napojení na oceánské nákladní koridory.

Přístavy a posádky jsou regionální herní odhady. U států s oceánským přístupem připadne na každý vnitrozemský přístav nejvýše 1 % námořního personálu, maximálně 200 lidí. U Ázerbájdžánu, Kazachstánu a Turkmenistánu obsahuje katalog `equipment-2000.tsv` lodě. Posádky pro ně hra vyčlení ze společných služeb do výše 1 % aktivního personálu s odpovídajícím podílem rozpočtu. Při načtení starší hry proběhne přidělení jednou a využije dostupné domácí skupiny.

Ve World 2000 simulace jednou za 75 dní zvažuje běžnou plavbu do sousedního sektoru a zpět. Interval je herní odhad, termíny se mezi zeměmi liší. Podmínkou je volná skupina, dostupná domovská základna, rozpočet, funkční vláda a žádný aktivní požadavek z fronty. Návrat využívá obvyklé náklady a zpoždění přesunů. Domovská základna během cesty zůstává v evidenci.

Počáteční průměrné stáří od 8 do 24,9 roku je reprodukovatelný odhad podle ID. Každý měsíc se přičte jeden měsíc a podíl investic na výdajích sníží průměrné stáří. Provozní příplatek je 0,9 % základních provozních výdajů za každý rok průměrného stáří nad osm let, nejvýše 35 % provozu a 55 % investic. Hradí se z investiční části stejného měsíčního rozpočtu. Mzdy a celková výše výdajů se tím nemění.

Loděnice jsou modelový podíl 1,8 % průmyslu v regionech s přístavem. Zaměstnanci jsou součástí průmyslové zaměstnanosti. Kapacita vychází z vyšší hodnoty výchozího a posledního průmyslového výkonu. Domácí zakázky nepřekročí dostupný výkon ani zbývající investice. Domácí kapacita ovlivňuje tempo obnovy. Peníze, pracovní místa a produkce se podruhé nepřičítají do národních účtů.

## Přepravní trasy

Průchody spojují devět zjednodušených mořských oblastí. Zařazení přístavu vychází ze země a souřadnic modelového terminálu. Geometrie uvnitř oblastí je zjednodušená. Přepravní jednotka představuje náklad za 10 milionů USD v modelových cenách. Slouží ke společnému rozdělení kapacity mezi různé druhy nákladu. Nelze ji převádět na skutečné lodě ani tuny bez dalších údajů.

| Průchod | Jednotky za měsíc | Poplatek v USD za jednotku |
| --- | ---: | ---: |
| Suezský průplav | 1 400 | 120 000 |
| Panamský průplav | 1 100 | 100 000 |
| Malacký průliv | 5 400 | 0 |
| Hormuzský průliv | 2 600 | 0 |
| Bospor a Dardanely | 2 300 | 0 |
| Gibraltar | 4 800 | 0 |
| Bab-al-Mandab | 3 400 | 0 |
| Dánské průlivy | 2 900 | 0 |

Jde o herní odhady pro ekonomický model. Omezení platí jeden měsíc. Pro každý průchod a měsíc určí datum, ID průchodu a nastavení náhody scénáře stejný výsledek i po načtení uložené hry. Pravděpodobnosti jsou modelové. Úplná uzávěra má pravděpodobnost 0,04 %, ztráta 60 % kapacity 0,61 % a ztráta 20 % kapacity 1,15 % za měsíc.

1. Ve World 2000 mají při vykládce přednost dříve vypravené zásilky. Další společnou kapacitu využijí potraviny, průmyslový obchod a poté fyzické dodávky paliv. Původní regionální energetické smlouvy se v tomto scénáři podruhé do námořní přepravy nezapočítávají. Ve scénářích bez fyzických účtů se dál vyřizují před potravinami. Pro potraviny zůstává jediná souhrnná jednotka. Průmyslový obchod dvou sousedů s námořními přístavy i obchod států s blízkými přístavy ve stejné oblasti využívá z 20 % moře. U vzdálenějších partnerů s přístupem k lodní dopravě činí tento podíl 80 %. Má-li jeden ze sousedů přístup k moři jen přes třetí stát, pro vzájemný obchod se uvažuje přímé spojení přes hranici.
2. Model řadí spojení podle doby plavby, čekání a poplatků. Po vyčerpání kapacity nabídne zbytek nákladu dalším trasám. Průmyslové objednávky mohou využít jinou dvojici domácích a zahraničních přístavů. Potraviny mají pevně smluvené koncové terminály. U tras přes moře bez určeného terminálu se využije největší potravinový přístav státu na příslušné pevnině. Na odděleném ostrově bez vlastního přístavu sdílejí jeho regiony jedno odhadnuté přístaviště. Pokud některý konec zůstane bez obsluhy, zásilka neodjede. Odhad dopadu obchodního omezení na potraviny používá kopii kapacity přístavů a průlivů z doby před naložením skutečných zásilek. U paliv lze využít další přístavy i pozemní tranzit. Pro LNG musí být k dispozici vývozní i dovozní terminál. Podrobnosti uvádí [energetická bilance](ENERGY.md).
3. Neodeslaná část se nepřičte k dovozu ani se neodečte ze zásob vývozce. Fronta ukazuje nevyřízený objem za měsíc. Další měsíc probíhá nové vyhodnocení poptávky. Už vypravené zásilky zůstávají na cestě až do vyložení. Trvání cesty určuje, kolik nákladu dorazí do uzávěrky. Při uzavření průlivu před lodí může dopravce využít jinou trasu. Bez průjezdné trasy nebo volné vykládky zásilka čeká. Podrobnosti popisují [dodavatelské řetězce](SUPPLY-CHAINS.md).
4. Průjezdní poplatky a čas vstupují do ceny přepravy průmyslových nabídek a do příští volby dodavatele. Přístavní tržby a poplatky jsou analytický rozklad. Nevzniká automatický dodatečný daňový příjem státu. Výchozí přístav započítá náklad při odeslání a cílový při vyložení. V obchodních účtech se zaplatí jednou.

Podrobnosti výpočtů obsahují `MaritimeAccounts.cs`, `MaritimeTrade.cs` a `SeaPassages.cs` v projektu WorldSim.Simulation. Testy jsou v `MaritimeTests.cs` a `web/tests/observer.spec.mjs`.
