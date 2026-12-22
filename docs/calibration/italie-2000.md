# Itálie a regionální rozdíly ve Světě 2000

## Co se mění v běžné simulaci

- **1–10.** Regiony dostávají různé výchozí hodnoty produkce na obyvatele, účasti na trhu práce, nezaměstnanosti, průmyslu, mezd, kupní síly a dostupnosti služeb. Výpočet zachovává součet produkce, pracovní síly a zaměstnaných. Pokud hra již má různou produkci na obyvatele, zachová dosavadní řadu. Na stěhování působí také náklady bydlení a dostupná práce. Uvnitř země mají regiony vazby na tři hlavní centra zaměstnanosti. Část rozpočtu veřejných služeb se přerozděluje podle počtu obyvatel. Příjemce může dohánět produktivitu díky vzdělání a fungujícím službám.
- **11, 12, 14–18 a 20.** Zahraniční poptávku nad rámec již zadaných tras rozděluje model podle regionálních pobytů, lůžek a odhadované přitažlivosti. Pobyty a jednodenní cesty mají odlišné útraty a jiné váhy zdrojových zemí. Přetížené, drahé či méně bezpečné oblasti ztrácejí část zákazníků ve prospěch alternativ pro stejný účel cesty. Sezóna ovlivňuje práci ve službách. Návštěvníci vytvářejí tlak na nájmy, vodu a dopravu. Důsledky se projevují v produktivitě a spokojenosti.
- **23–26 a 30.** Šest italských stran má samostatné programy, členy, preference, finance a mandáty. Mohou podpořit společného kandidáta, o rozdělení míst na kandidátkách rozhodují vlastní hlasy. Rivalitu ovlivňují bloky, společná vládní účast a hlasování. Po pádu vlády má přednost jiná politická většina. Při patu a vysokém dluhu, finanční tísni nebo recesi může většina dočasně podpořit vládu odborníků. Po 180 dnech může následovat vypsání voleb. Volební pravidla se řídí dobou hlasování.
- **39, 47 a 51.** Mezinárodní migrace reaguje i na neuspokojenou poptávku v oborech, ve kterých pracují lidé v zemi původu. Dluhopisy se refinancují podle skutečně splatných měsíčních objemů v modelu. Slabé investice, nízký vznik nových firem a nedostatečné domácí úspory zpomalují růst produktivity zejména ve vyspělých ekonomikách.
- **53, 54 a 58.** Ostrovy mají odlišenou dostupnost, cenu zásobování a trajektové spojení. Pobřežní a horské cíle mají různé měsíční profily. V detailu regionu jsou vidět dopady návštěvnosti na vodu a přetížení. Profil strany ukazuje volební blok, porovnání stran také rivalitu.

## Vstupy a meze přesnosti

Katalog [regions-2000.json](../../data/catalogs/regions-2000.json) sestavuje [přípravný skript](../../scripts/prepare-regions-2000.py) z dat Eurostatu za rok 2000. Skript lze spustit z kořene repozitáře příkazem `python3 scripts/prepare-regions-2000.py`. Hra načítá vloženou kopii bez síťových požadavků.

| Území | Regiony | HDP a průmysl | Nezaměstnanost | Aktivita | Lůžka | Příjezdy do ubytování |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Itálie | 110 | 110 | 95 | 96 | 66 | 66 |
| Španělsko | 52 | 52 | 52 | 52 | 50 | 50 |
| Francie | 93 | 93 | 93 | 93 | 93 | 93 |
| Německo | 16 | 16 | 16 | 16 | 16 | 16 |
| Řecko | 13 | 13 | 13 | 13 | 12 | 12 |
| Portugalsko | 20 | 20 | 17 | 20 | 20 | 18 |
| Chorvatsko | 21 | 21 | 0 | 0 | 21 | 21 |
| Rakousko | 9 | 9 | 9 | 9 | 9 | 9 |
| Belgie | 11 | 0 | 11 | 11 | 11 | 11 |
| Polsko | 16 | 16 | 16 | 16 | 16 | 16 |
| Celkem | 361 | 350 | 322 | 326 | 314 | 312 |

Počty vyjadřují pokrytí včetně rozpočítaných pozorování. Jedna statistická oblast může pokrývat několik herních regionů. Podrobnější řady mají přednost. Hranice dobových a herních oblastí se liší zejména u později rozdělených provincií, v pařížské aglomeraci a Portugalsku.

- [HDP na obyvatele](https://ec.europa.eu/eurostat/databrowser/view/nama_10r_3gdp/default/table?lang=en) v EUR a [hrubá přidaná hodnota](https://ec.europa.eu/eurostat/databrowser/view/nama_10r_3gva/default/table?lang=en) v odvětvích B–E vůči celku určují relativní váhy.
- [Nezaměstnanost ve věku 15–74 let](https://ec.europa.eu/eurostat/databrowser/view/lfst_r_lfu3rt/default/table?lang=en) a [aktivita ve věku 15–64 let](https://ec.europa.eu/eurostat/databrowser/view/lfst_r_lfp2actrt/default/table?lang=en) se přepočítávají vůči národní pracovní síle. Místní mzdy, nájmy, služby a produktivita jsou odhady. Vyrovnání pracuje s 16 % rozpočtu služeb, omezuje výkyvy a zachovává celkový objem.
- [Lůžka](https://ec.europa.eu/eurostat/databrowser/view/tour_cap_nuts3/default/table?lang=en), [zahraniční hosté](https://ec.europa.eu/eurostat/databrowser/view/tour_occ_arn2/default/table?lang=en) a [přenocování](https://ec.europa.eu/eurostat/databrowser/view/tour_occ_nin2/default/table?lang=en) pokrývají ubytování I551–I553. U 127 regionů je počet lůžek přímý, u dalších 187 jde o rozdělení regionálního zbytku podle obyvatel a rekreačních středisek. Pro chybějící oblasti se využívá zbytek národního součtu. V zemích bez regionálních podkladů zůstává původní odhad přes hlavní uzel.
- [Mezinárodní příjezdy](https://data.worldbank.org/indicator/ST.INT.ARVL) se podle země liší metodikou. Registrace hostů v ubytování mohou jednu cestu započíst vícekrát nebo nezachytit pobyt u příbuzných. Poměr obou údajů proto slouží jako odhad podílu cest s noclehem. Simulace sleduje cesty, nikoliv unikátní osoby. Skutečně uskutečněné cesty dále omezuje dostupnost služeb, lůžek, dopravy a peněz.
- Z historického rozdělení volebních bloků se ponechalo 285 a 246 mandátů. Rozklad na DS, PPI, Verdi, FI, AN a CCD je odhad. [Volby 2001](https://en.wikipedia.org/wiki/2001_Italian_general_election) a [Mattarellum](https://en.wikipedia.org/wiki/Mattarella_Law) slouží k ověření konstrukce systému. Smíšená volba do sněmovny používá 475 obvodů a přibližný odpočet za získané obvody. Pro období 2006–2017 je zjednodušeně zahrnuta většinová prémie. Od roku 2018 má model 232 obvodů, od roku 2022 pak 147 ze 400 míst. Hlasování ze zahraničí, menšinové výjimky a jednotlivé hranice obvodů nejsou samostatné. Historický výsledek není cílem výpočtu.
- Splatnosti používají tři modelové lhůty 12, 60 a 180 měsíců. Při zahájení hry nebo chybějícím či neodpovídajícím rozpisu se stávající dluh rovnoměrně rozloží v rámci každé lhůty. Další emise mají vlastní měsíc splatnosti. Zůstatky zohledňují splátky, odpisy a kurzové přecenění.

## Výsledek kalibrace 2000–2004

Příkaz `dotnet run --no-build -c Release --project src/WorldSim.Cli -- audit-all data/scenarios/00-world.json 1827 2000` prošel 60 měsíčních uzávěrek bez porušení kontrolních podmínek. [Výsledky všech 198 zemí](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/italie-2004.csv) porovnávají [stav před touto úpravou](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/izrael-2004.csv) se stejným počátečním rokem a semenem 2000. Referenční sloupce jsou převzaté z [historického srovnání](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/po-rozsireni-2004.csv). Růst HDP srovnává průměrný reálný výkon v letech 2000 a 2004. Růst populace vychází ze středního stavu obou let. Nezaměstnanost je průměrem měsíčních hodnot za rok 2004.

| Itálie | Před úpravou | Po úpravě | Historický údaj |
| --- | ---: | ---: | ---: |
| Růst reálného HDP | 5,72 % | 3,62 % | 3,86 % |
| Růst populace | 1,53 % | 1,53 % | 1,56 % |
| Nezaměstnanost | 10,20 % | 8,91 % | 7,87 % |

[Regionální kontrola roku 2000](italie-regiony-2000.csv) zahrnuje všech 375 herních regionů deseti zemí včetně regionů bez mapování na Eurostat. Index produkce na obyvatele je v CSV vyjádřen jako poměr k národnímu průměru. Nezaměstnanost je uvedena při zahájení hry a na konci prosince. Sloupec `mapped` označuje regiony s přiřazeným statistickým profilem. Sloupec `foreign_requested` zachycuje poptávku po zahrnutí cen a přístupnosti před omezením kapacitou či rozpočtem. Návštěvnost sčítá skutečně odbavené zahraniční jednodenní cesty a cesty s pobytem. Měsíc špičky je měsíc s největším počtem zahraničních cest.

| Provincie | HDP na obyvatele při startu, Itálie = 100 | Výchozí nezaměstnanost | Cesty za rok | Měsíc špičky |
| --- | ---: | ---: | ---: | ---: |
| Milán | 169,7 | 4,15 % | 657 228 | 6 |
| Neapol | 67,7 | 21,99 % | 639 185 | 8 |
| Řím | 142,2 | 11,04 % | 5 604 385 | 7 |
| Benátky | 108,4 | 3,87 % | 1 704 731 | 8 |
| Bolzano | 145,4 | 2,17 % | 1 449 872 | 2 |
| Rimini | 99,3 | 10,26 % | 615 133 | 8 |

Průměrná absolutní chyba je v procentních bodech. Každá země má stejnou váhu a pro každý ukazatel se vynechávají pouze státy bez příslušné reference.

| Ukazatel | Počet zemí | Před úpravou | Po úpravě | Deset zemí před | Deset zemí po |
| --- | ---: | ---: | ---: | ---: | ---: |
| Růst reálného HDP | 195 | 11,414 | 11,637 | 4,140 | 4,351 |
| Růst populace | 197 | 0,362 | 0,360 | 0,368 | 0,368 |
| Nezaměstnanost | 182 | 1,927 | 1,930 | 2,199 | 2,057 |

### Co ještě nesedí

Itálie se ve sledovaném období přiblížila všem třem referencím. U obyvatel činí posun jen 0,0014 procentního bodu. V celé skupině deseti zemí se snížila chyba nezaměstnanosti, u HDP se zvýšila. Z celosvětových 195 zemí s referencí HDP se růst přiblížil historickému údaji u 90 zemí. Jde o jeden běh, na jehož období byly některé parametry laděny. Přenos na jiná období a náhodná semena zůstává neověřený.

| Odchylka modelu od reference v procentních bodech | Největší rozdíly v deseti zemích | Největší rozdíly na světě |
| --- | --- | --- |
| Růst reálného HDP | Polsko +20,12, Portugalsko +7,53 | Rovníková Guinea −121,12, Libérie +51,82 |
| Růst populace | Chorvatsko +2,83, Španělsko −0,36 | Moldavsko −5,20, San Marino −4,62 |
| Nezaměstnanost | Polsko −5,80, Portugalsko −4,04 | Alžírsko +13,17, Kosovo +12,56 |

V roce 2000 dorazili zahraniční návštěvníci do všech 110 italských provincií. Vstupní roční objem je 62,70 milionu cest, upravená poptávka 60,26 milionu a skutečně se v modelu uskutečnilo 30,45 milionu, z toho 16,47 milionu s noclehem. Řím získal 18,4 % cest. U celkových počtů je třeba dále rozlišit vliv rozpočtů návštěvníků, kapacit dopravy, lůžek a místních služeb. Samotné zachování národního součtu při rozdělování výchozí poptávky nezaručuje stejný počet odbavených cest.
