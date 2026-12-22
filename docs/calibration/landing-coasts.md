# Výsadky mimo přístav ve World 2000

Simulace vybírá pobřežní region a způsob výsadku. Pro daný cíl porovná obsazenost obrany, čas přepravy, počasí, terén, velikost dostupného pobřeží a možnost postupu k blízkému přístavu. Dosažení pobřeží nezakládá nárok na území. K obsazení regionu je nutný výsledek pozemního boje.

## Geografie

Katalog zahrnuje 1 453 regionů ve 155 zemích. Z toho 1 048 regionů leží mimo dosavadní seznam námořních přístavů s přístupem k oceánu. Ontarijské pobřeží Hudsonova zálivu je přístupné z moře, přístavy na Velkých jezerech zůstávají vnitrozemské. Stejně tak zůstává oddělené Kaspické moře. Regionální hranice pocházejí z herní mapy. Při generování se odstraní sdílené pozemní hranice, vnitřní jezera a řezy na datové hranici.

Výpočet používá [GMT Earth Relief](https://www.generic-mapping-tools.org/remote-datasets/earth-relief.html), konkrétně [SRTM15 v2.7 po 10 úhlových minutách](https://oceania.generic-mapping-tools.org/server/earth/earth_relief/earth_relief_10m_g.grd). Generátor ověřuje kontrolní součet vstupního souboru. Vyžaduje Python, NumPy a libnetcdf.

```sh
python3 scripts/prepare-landing-coasts.py /cesta/earth_relief_10m_g.grd
```

Délka úseků váží průměr převýšení na pevninské straně a hloubky na mořské straně. Vyšší převýšení zvyšuje obtížnost výsadku. Mělká voda omezuje zejména techniku. Hluboká voda na mořské straně slouží jako ukazatel vystavení vlnám. Hodnoty popisují regionální podmínky. Rozlišení zhruba 18 km ve směru sever–jih neumožňuje lokalizovat konkrétní útes, písečnou pláž, přílivovou mělčinu ani použitelný vjezd do přístavu.

## Pravidla simulace

- Výška vln vychází z polohy, sezony, třídenního vývoje počasí a denního kolísání. Všichni účastníci mají pro stejné místo a den stejné počasí. Vysoké vlny mohou vykládku úplně zastavit.
- Kapacitu pro osoby a náklad sdílejí účastníci výsadku v regionu. Plovoucí záloha se do pozemního boje zapojí až po vyložení. První vlna při otvírání nové fronty má prostor i na základní techniku. Další oddíly mohou čekat na její vyložení. Během čekání nezískávají odpovídající tanky ani dělostřelectvo.
- Zhoršené podmínky omezují tok zásob a námořní podporu. První tři dny po vylodění zvyšují riziko přímých bojových ztrát podle podílu nově příchozích. Ztráty z ostřelování a ztráty na lodích se nepřičítají podruhé.
- Práce na předmostí pokračují s dostatečnými dodávkami a bez izolace. Po 12 pracovních dnech lze využít plovoucí molo. Rozvoj pokračuje do 28 pracovních dnů. Bouře a blokáda mohou část práce zničit. Molo zvyšuje propustnost této operace, do civilní dopravy nepřidává trvalý přístav.
- Pokud je v sousedství přístav, může na něj po obsazení pobřeží vyrazit část vybaveného výsadku. Vyžaduje platný mandát, bezpečnou výchozí oblast, pozemní spojení a volnou kapacitu. Na předmostí zůstává záloha. O přístav se vede samostatná bitva. Využití dobytého terminálu vyžaduje alespoň sedm dní kontroly, funkční infrastrukturu a nenarušenou okupaci.

Časové prahy, převod počasí na výšku vln a koeficienty propustnosti a ztrát jsou parametry simulace. Jejich hodnoty nejsou historicky ověřené výkony jednotlivých armád.

## Kontrola

Testy v `WorldIntegrationTests.Landing.cs` zahrnují geografii, přepravní omezení, přerušení stavby, ztráty, načtení uložené hry a návazný přesun. V integračním testu je jedinou povolenou oblastí výsadku Jižní Karolína. V této oblasti scénář nemá přístavní terminál. Po skutečném příchodu výsadku test vloží výsledek vítězné bitvy a ověří rozdíl mezi pouhým ukončením bojů, vojenskou kontrolou a narušenou okupací.

V příkazu `front-audit` s volbou `--losses` sledují položky `peakOpenShore`, `peakAwaitingUnload`, `piers` a `portObjectives` postupně maximum vojáků na otevřeném pobřeží, maximum vojáků čekajících na vyložení techniky, místa se zprovozněným molem a skutečně zahájené postupy k přístavu.

## Před kalibrací zásobování

Při hodnotě generátoru 17 a limitu 180 dní daly dva běhy s nezměněnou geografií světa následující výsledky.

| Scénář | Pozemní střety ve dnech | Nejvíce vojáků na otevřeném pobřeží | Nejvíce vojáků čekajících na techniku při vykládce | Plovoucí molo |
|---|---:|---:|---:|---|
| Čína proti Tchaj-wanu | 122 | 350 246 | 17 179 | Tchaj-wan |
| Rusko a Čína proti USA | 121 | 0 | 0 | žádné |

Na Tchaj-wanu zvolila AI výsadek mimo přístav, přestože v regionu přístav existuje. Mír nastal 10. června 2000. Na Aljašce zvolila přístavní přístup. Počty jsou nezávislá denní maxima. Vysoký počet vojáků na Tchaj-wanu vedl ke kontrole vykládky zásob. Původně se vliv počasí započítal při odeslání a po příjezdu se veškeré zásoby vyložily během jediného dne.

```sh
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll front-audit data/scenarios/00-world.json 180 17 --losses CHN TWN
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll front-audit data/scenarios/00-world.json 180 17 --losses RUS USA
```

## Kalibrace vykládky zásob

[Roland G. Ruppenthal, Logistical Support of the Armies, sv. I, kap. X, tabulka 7](https://www.ibiblio.org/hyperwar/USA/USA-E-Logistics1/USA-E-Logistics1-10.html) uvádí skutečně vyložené zásoby pro pláže Omaha a Utah. [Přepis denních údajů](shore-supply-reference.csv) obsahuje 23 dnů od 8. do 30. června 1944. První dva dny v prameni chybí. Pro porovnání bereme průměr obou sloupců pláží a převádíme jednu britskou tunu na 1,0160469088 metrické tuny. Součtový sloupec se u několika dnů liší od součtu pláží.

Referenční profil představuje jednu rozlehlou oblast s příznivým terénem, klidným mořem, bez poškození a bez převahy některé strany na moři. Základ je 1 700 t/den. Prvních devět pracovních dní přidává každý den 620 t/den, dalších čtrnáct po 230 t/den. Strop referenčního profilu je 10 500 t/den. Při porovnání křivky rozvoje s historií dosazujeme za pracovní dny uplynulé dny od vylodění. V simulaci se mohou práce přerušit nebo část pokroku ztratit.

| Období | Skutečnost v t/den na pláž | Referenční kapacita v t/den | Rozdíl |
|---|---:|---:|---:|
| 8.–18. 6. | 5 360 | 5 827 | +8,7 % |
| 23.–30. 6. | 10 383 | 9 896 | −4,7 % |

Dne 19. června začala bouře. Od 20. do 22. června klesl průměr na 663 t/den na pláž. Tyto čtyři dny jsou mimo porovnání klidného moře. Bouři v modelu řeší skutečné podmínky herního dne. Molo částečně tlumí vlny, samostatná druhá kapacita za molo se nepřičítá. Extrémní vlny mohou vykládku zastavit i s molem.

Jde o kontrolu řádu velikosti na jednom historickém případu. Skutečně dodané množství záviselo i na dostupnosti lodí, poptávce a zásobách. Data neurčují přesnou kapacitu současných armád ani výšku vln. Terén, mělčiny, námořní převaha, poškození infrastruktury a průběh počasí upravují výkon konkrétního regionu.

## Účtování a posily

- Každá zásilka na otevřené pobřeží má fyzické místo vykládky a den příjezdu. Denní tunáž daného pobřeží sdílejí spojenci i oddíly pokračující do vnitrozemí. Přeprava osob a techniky má vlastní kapacity v odlišných jednotkách.
- Při nedostatku místa má v rámci skladu přednost nejdříve připlulá zásilka. Zbytek každé komodity zůstane se stejným datem příjezdu ve frontě a započítá se do již zaplaceného množství. Letecká dodávka má samostatný čas příjezdu. Opětovné otevření běžného přístavu umožní převzít čekající náklad.
- AI vyhradí 20 % obvyklé propustnosti na výpadky a rozdělí plánovanou kapacitu mezi účastníky výsadku. Na vojáka počítá nejméně 22 kg zásob za den, při větší spotřebě použije spotřebu z posledního dne. Obě hodnoty jsou modelové. Limit ovlivní odeslání dalších oddílů i rozšíření předmostí z plovoucí zálohy. Samotné snížení limitu neodstraňuje vyloděné jednotky.
- Testy v `WorldIntegrationTests.ShoreSupply.cs` ověřují referenční profil, podíl spojenců, náročnost mechanizovaných jednotek, poškození, bouře, rozdělení nákladu, uložení fronty, účtování a souběh námořní a letecké dopravy.

## Po kalibraci zásobování

Stejný limit 180 dnů a stejné příkazy jako výše. Změna hodnoty generátoru ovlivňuje i další události světa. Počet dní ve frontě zahrnuje každý den, kdy po vykládce zbyly již dorazivší zásoby. Poslední sloupec je podmnožinou těchto dnů.

| Scénář | Generátor | Dny pozemních střetů | Maximum vojáků mimo přístav | Vyloženo zásob celkem v t | Největší fronta v t | Dny s frontou | Z toho bez vykládky |
|---|---:|---:|---:|---:|---:|---:|---:|
| Čína proti Tchaj-wanu | 17 | 166 | 140 400 | 287 992 | 8 690 | 50 | 8 |
| Čína proti Tchaj-wanu | 42 | 41 | 140 295 | 52 055 | 6 303 | 8 | 3 |
| Čína proti Tchaj-wanu | 73 | 145 | 140 558 | 222 613 | 9 996 | 42 | 6 |
| Rusko a Čína proti USA | 17 | 121 | 0 | 0 | 0 | 0 | 0 |

U Tchaj-wanu s generátorem 17 se přes otevřené pobřeží vykládalo 153 dnů s maximem 3 872 t za den. Ke konci běhu válka pokračovala. S generátorem 42 byl uzavřen mír 25. března. Aljašský scénář využil přístav a všechna pole původního auditu zůstala shodná. Nuly v tabulce u přístavu se vztahují pouze na zásobování přes otevřené pobřeží.

Příkaz `front-audit --losses` sleduje celkové množství vyložených zásob (`shoreTons`), denní maximum (`peakDailyShoreTons`), největší objem čekajících zásob (`peakShoreQueueTons`) a počty dnů s vykládkou (`shoreDeliveryDays`), s frontou (`shoreQueueDays`) a s čekajícími zásobami bez vykládky (`shoreBlockedDays`).
