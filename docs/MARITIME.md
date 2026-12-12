# Námořní účty a přístavy ve World 2000

## Kde hledat výsledky

- V profilu země otevřete **Armáda → Námořnictvo**. U států se známým nebo odhadnutým námořním personálem je dostupný registr flotil. Rozbalením řádku získáte posledních 12 uzavřených měsíců.
- Na mapě zapněte **Civilní terminály** a vyberte kotvu. Přístav lze také vybrat v nabídce **Terminály** v profilu země nebo regionu. Provozní data se objeví po první měsíční uzávěrce.
- Historické lokality v atlasu si ponechávají původní pozorování. Odkaz na nejbližší modelový přístav do přibližně 250 km je geografická pomůcka. Může vést i přes hranici. Historický přístav a regionální terminál mohou představovat různé lokality.
- Uložené stavy zobrazují údaje dostupné k vybranému datu. Starší uložené hry získají nové účty při další uzávěrce. Historie se zpětně nedopočítává.

## Flotily a loděnice

Rozdělení je účetní. Výchozími údaji jsou počty osob a schválené rozpočty námořnictva ve scénáři. Registr seskupuje personál podle domovského regionu. Větší skupiny se dělí na nejvýše šest flotil po přibližně 10 000 lidech. Zbytek personálu bez domovské základny dostane samostatné označení. Každá položka má stálé ID, vlastní průměrné stáří a měsíční výdaje rozdělené podle podílu osob. Poloha sleduje největší skupinu příslušného domovského regionu. Flotily z jednoho regionu tak mohou sdílet polohu. Pohyb zůstává autonomní.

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

1. První se účtují smluvní dodávky energie včetně obnovených dodávek, potom potraviny a průmyslový obchod. Pro potraviny zůstává jediná souhrnná jednotka. Při výpočtu průmyslového obchodu mezi přístavními státy se uvažuje námořní podíl 20 % u blízkých přístavů ve stejné oblasti a 80 % jinde. Obchod bez vhodných přístavů se řídí stávajícím modelem.
2. Model řadí spojení podle doby plavby, čekání a poplatků. Po vyčerpání kapacity nabídne zbytek nákladu dalším trasám. Průmyslové objednávky mohou využít jinou dvojici domácích a zahraničních přístavů. Energie a potraviny mají pevně smluvené koncové terminály.
3. Neodeslaná část se nepřičte k dovozu ani se neodečte ze zásob vývozce. Fronta ukazuje nevyřízený objem za měsíc. Další měsíc probíhá nové vyhodnocení poptávky. Odhad dnů plavby slouží k porovnání tras. Nepředstavuje samostatnou denní simulaci zásilky na moři.
4. Průjezdní poplatky a čas vstupují do ceny přepravy průmyslových nabídek a do příští volby dodavatele. Přístavní tržby a poplatky jsou analytický rozklad. Nevzniká automatický dodatečný daňový příjem státu. Při měření výkonu se zásilka objeví v obou přístavech, v obchodních účtech jednou.

Podrobnosti výpočtů obsahují `MaritimeAccounts.cs`, `MaritimeTrade.cs` a `SeaPassages.cs` v projektu WorldSim.Simulation. Testy jsou v `MaritimeTests.cs` a `web/tests/observer.spec.mjs`.
