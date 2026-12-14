# Regionální ubytování v roce 2000

Katalog `visitor-accommodation-2000.json` obsahuje 89 přímých regionálních pozorování kapacity ubytování. V 87 regionech obsahuje také odhad počtu nocí pro domácí a zahraniční návštěvníky zvlášť.

[Kapacita](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/tour_cap_nuts2?lang=en&freq=A&time=2000), [příjezdy](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/tour_occ_arn2?lang=en&freq=A&time=2000) a [přenocování](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/tour_occ_nin2?lang=en&freq=A&time=2000) pocházejí z Eurostatu. Používají společný souhrn I551–I553, absolutní počty NR a kalendářní rok 2000. Jednotkou kapacity je jedno lůžko. Počet dostupných lůžkonocí v měsíci dále závisí na počtu dnů a provozních omezeních simulace. Stejná výchozí kapacita v každém měsíci je odhad. Sezónní uzavírání zařízení není ve výkazu zachyceno.

## Pokrytí

- [Česko a Polsko](../../data/research/inbox/m5-real-economy/central-europe-and-norway-regional-tourism-1999-2001/packet.json) mají 19 přímo odpovídajících jednotek. Jde o Prahu, Středočeský a Moravskoslezský kraj a všech 16 polských vojvodství. Ostatní české statistické oblasti sdružují více krajů. U Prahy dříve zadaných 68 379 lůžek souhlasí s výkazem.
- [Dalších 70 území](../../data/research/inbox/m5-real-economy/europe-regional-accommodation-2000/packet.json) tvoří 11 belgických oblastí, 16 německých zemí, 9 rakouských zemí, 12 evropských nizozemských provincií, 5 dánských regionů, Londýn, 11 řeckých oblastí, Algarve, Azory, Madeira, Valle d’Aosta a Stockholm. U Řecka vynecháváme sporný překryv s Athosem a nedostupná data pro Západní Makedonii.
- Pro Belgii, Německo, Rakousko, evropské Nizozemsko a Polsko součty všech pěti použitých ukazatelů odpovídají národnímu výkazu. V Dánsku je součet lůžek o 52 nižší. Rozdíl zůstává nepřiřazený. Historická data v pozdějším územním členění se vztahují na herní geometrii příslušného regionu.
- Pro Azory a Madeiru jsou doložena lůžka. Údaje o zahraničních příjezdech a nocích jsou v řadách skryté. Délka pobytu se tam nadále určuje obecným postupem.

## Pobyty a výdaje

Délku pobytu zahraničních návštěvníků určuje podíl přenocování a příjezdů zahraničních hostů (FOR). Pro domácí pobyty se od obou celkových ukazatelů (TOTAL) odečte odpovídající zahraniční hodnota. Teprve poté vypočteme podíl, který zaokrouhlíme na nejbližší celou noc. Uvedené průměry popisují pobyt v jednom vykazovaném zařízení. Návštěvník měnící ubytování může mít více příjezdů.

| Cíl | Lůžka | Zahraniční příjezdy | Zahraniční přenocování | Noci na pobyt ve hře |
| --- | ---: | ---: | ---: | ---: |
| Praha | 68 379 | 2 319 272 | 6 377 035 | 3 |
| Mazovsko | 30 479 | 650 565 | 1 275 715 | 2 |
| Hesensko | 214 613 | 2 592 228 | 5 061 995 | 2 |
| Londýn | 191 811 | 8 852 000 | 34 761 050 | 4 |

[Britský IPS, tabulka 4.11](https://doc.ukdataservice.ac.uk/doc/4397/mrdoc/pdf/a4397ucb.pdf#page=99) odhaduje pro Londýn 82,04 milionu nocí zahraničních návštěvníků v širším vymezení včetně soukromých pobytů. Tento údaj nelze celý přiřadit lůžkům registrovaných zařízení. Totéž platí pro celkové výdaje návštěvníků a příjmy jednotlivých poskytovatelů. Místní ceny služeb zatím zůstávají odhadem.

## Měsíční sezónnost

Sezónní váhy rozdělují poptávku po návštěvách mezi měsíce. Národní hodnoty z [měsíčních výkazů](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/tour_occ_nim?lang=en&sinceTimePeriod=1999-01&untilTimePeriod=2006-12&unit=NR&nace_r2=I551-I553&c_resid=TOTAL) a [ročních výkazů](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/tour_occ_ninat?lang=en&sinceTimePeriod=1999&untilTimePeriod=2006&unit=NR&nace_r2=I551-I553&c_resid=TOTAL) Eurostatu se v současném scénáři používají v 796 regionech 31 zemí. Přenos národního rozložení přenocování na konkrétní regiony a na jednodenní cesty je odhad. Lůžková kapacita i celoroční poptávka zůstávají samostatnými vstupy.

| Způsob určení sezónnosti | Země |
| --- | --- |
| Všech dvanáct měsíců roku 2000 | Belgie, Dánsko, Island, Itálie, Kypr, Lichtenštejnsko, Lucembursko, Německo, Norsko, Rakousko, Řecko, Slovinsko, Španělsko, Švýcarsko |
| Rozložení ročního objemu podle domácích a zahraničních pobytů v nejbližších úplných letech z [dřívější dávky](../../data/research/inbox/m5-real-economy/central-europe-tourism-spending-and-monthly-seasonality-1999-2001/packet.json) | Česko 2002–2004, Polsko a Slovensko 2003–2005 |
| Tři nejbližší srovnatelná roční rozložení | Británie, Bulharsko, Finsko, Chorvatsko, Litva, Lotyšsko, Maďarsko, Nizozemsko, Portugalsko, Rumunsko, Švédsko |
| Jedno úplné srovnání v roce 2002 | Irsko |
| Hotelové řady v letech 2004–2006 a roční hodnota za hotely roku 2000 | Estonsko |
| Květen až září 2000 přímo, ostatní měsíce podle hotelů 2001–2003 | Francie |

[Nová dávka](../../data/research/inbox/m5-real-economy/europe-tourism-seasonality-and-annual-controls-1999-2006/packet.json) uchovává časové řady odděleně. Měsíční rozložení přijímáme přímo při dvanácti kladných hodnotách bez příznaku nízké spolehlivosti a odchylce měsíčního součtu od roční hodnoty do 1 %. Jde o zvolenou kontrolní toleranci. Například německá řada má měsíční součet o 677 390 nocí nižší, tedy přibližně o 0,23 %. Jednotlivé měsíce se normalizují jejich vlastním součtem. Pro Švédsko je rozdíl přes 35 %, proto jsme vzali podíly měsíců z let 2001–2003. V Británii se výkazy liší o 2,69 % a podíly vycházejí z let 1999, 2001 a 2004.

Když přímá řada není použitelná, počítáme průměr měsíčních podílů srovnatelných let v období 1999–2006. Zbývající objem roku 2000 rozdělíme mezi chybějící měsíce s dorovnáním největších zbytků. Ve Francii zůstávají hodnoty od května do září přesně zachovány. Pro zbytek roku poskytují [hotely a podobná zařízení](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/tour_occ_nim?lang=en&sinceTimePeriod=1999-01&untilTimePeriod=2006-12&unit=NR&nace_r2=I551&c_resid=TOTAL) náhradní profil. V Irsku byly pozdější měsíce s příznakem nízké spolehlivosti vyřazeny.

Praha si ponechává vlastní regionální řadu. Územní výjimky jsou ve sloupci `tourismExcludedRegions` dané země. Například Karibik nepřebírá nizozemskou sezónu a Grónsko nepřebírá dánskou. V těchto územích zůstává obecný odhad podle zeměpisné šířky.

## Obnova

Příkaz `node scripts/prepare-tourism-seasonality-2000.mjs` obnoví národní měsíční profily a územní výjimky v souboru `data/catalogs/opening-calibration-2000.json`.

Spusťte `node scripts/prepare-regional-tourism-2000.mjs` a následně `node scripts/prepare-airport-opening-2000.mjs`. První příkaz ověří území, jednotky i součty a obnoví katalog. Druhý převezme délku pobytu pro [linky s Heathrow](letecka-doprava-2000.md). Výslovně zadané trasy a destinace ve scénáři mají přednost. Test `HistoricalAirTrafficTests` kontroluje kapacity a délky pobytu po načtení historického světa a ověřuje tržby, lůžkonoci i skutečně odbavené cestující při lednové uzávěrce.
