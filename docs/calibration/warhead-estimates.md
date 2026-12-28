# Výchozí počty jaderných hlavic

Pro 1. leden 2000 používáme odhad vojenských zásob za poslední dokončený rok před začátkem hry. Hans M. Kristensen a Robert S. Norris zveřejnili historickou řadu v roce 2013. Z [obrázku 2 ve studii Global nuclear weapons inventories, 1945–2013](https://www.tandfonline.com/doi/pdf/10.1177/0096340213501363#page=5) přebíráme jediný řádek za rok 1999. Pozdější vývoj zásob určuje [simulace](nuclear-policy.md).

| Stát | Počet hlavic |
|---|---:|
| USA | 10 685 |
| Rusko | 13 188 |
| Spojené království | 240 |
| Francie | 450 |
| Čína | 232 |
| Izrael | 70 |
| Indie | 8 |
| Pákistán | 8 |
| **Celkem** | **24 881** |

Počty zahrnují rezervy. Hlavice vyřazené z vojenských zásob, které čekají na demontáž, nezapočítáváme. Číselná přesnost odpovídá zvolené historické řadě. Skutečné stavy k 1. lednu se mohly lišit. Národní součty neposkytují podklad pro skutečné rozmístění uvnitř země. To se odhaduje pro herní svět.

V [katalogu](../../data/catalogs/world-2000-profile.json) má každý odhad počet kusů, datum účinnosti ve scénáři a odkaz na zdroj `warheads1999`. Když odhad chybí, hra nemá podklad pro přidělení počátečních zásob. Veřejný postoj, účast na smlouvě o nešíření jaderných zbraní a počty hlavic se vedou odděleně. U Izraele tak zůstává zachována veřejná nejednoznačnost i při zahrnutí odhadu.

[Test výchozích zásob](../../tests/WorldSim.Tests/HistoricalWarheadsTests.cs) kontroluje hodnoty jednotlivých zemí, datum, zdroj, součet a oddělení od veřejného postoje.
