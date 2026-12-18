# Doplňující ekonomické údaje pro začátek roku 2000

[Dodatečný katalog](../../data/catalogs/opening-economy-2000.json) doplňuje chybějící údaje pro 144 zemí. Každý z 292 záznamů nese zemi, ukazatel, zdroj, rok a hodnotu nebo pět podílů ze stejného šetření. Načítá se při sestavení scénáře World 2000. Pokud údaj nově obsahuje i hlavní katalog, je nutné doplněk přegenerovat. Přímé bilance českých a slovenských bank mají přednost.

[Druhá dávka](opening-economy-completion.md) doplňuje zbývající kombinace zemí a ukazatelů. Počty a výsledky níže popisují stav po první dávce.

## Kde se vstupy uplatňují

Počet zemí v tabulce odpovídá 198 správám na počátku hry. Černá Hora a Jižní Súdán ještě nevystupují samostatně. Počty zahrnují i původní scénářové hodnoty, například pro KLDR. Udávají počet vyplněných polí. Čísla ve sloupci „po“ proto nelze vydávat za počet nezávislých měření.

| Ukazatel | Před | Doplněno | Po | Využití |
|---|---:|---:|---:|---|
| Spotřeba domácností / HDP | 151 | 44 | 195 | Počáteční poptávka a základ daní ze spotřeby |
| Tvorba hrubého fixního kapitálu / HDP | 149 | 46 | 195 | Investice a výrobní kapacita |
| Růst reálného HDP v roce 2000 | 188 | 7 | 195 | Počáteční fáze hospodářského cyklu |
| Medián růstu v letech 1996–1999 | 189 | 6 | 195 | Trend před začátkem hry |
| Hrubé národní úspory / HDP | 122 | 43 | 165 | Vlastní zdroje pro financování investic |
| Úvěry soukromému sektoru / HDP | 118 | 55 | 173 | Objem úvěrů a splatnost |
| Kapitál bank / aktiva | 72 | 13 | 85 | Výchozí vlastní kapitál |
| Nevýkonné úvěry / úvěry | 75 | 14 | 89 | Část portfolia ohrožená ztrátou |
| Celková produktivita faktorů | 117 | 2 | 119 | Výchozí technologie |
| Pracovní doba | 67 | 3 | 70 | Odpracované hodiny na pracovní místo |
| Výdaje na výzkum / HDP | 75 | 8 | 83 | Financování výzkumu |
| Rozdělení příjmů podle pětin obyvatel | 1 | 51 | 52 | Disponibilní příjmy, nákupy, úspory, nerovnost |

Pro Niue, Západní Saharu a Vatikán stále chybí srovnatelné národní účty pro první čtyři řádky. V případě členěných území se pro celek nepoužívají průzkumy omezené na jediné území. U příjmů si JAR zachovává vlastní kalibraci.

## Výběr a přepočty

Pozorování z jediného roku a trvalý parametr simulace se mohou lišit. U nově doplněných podílů spotřeby, investic a úspor se dlouhodobý parametr posune o třetinu rozdílu mezi původní neutrální hodnotou a údajem z roku 2000. Například u Tchaj-wanu je zjištěná míra investic 26,32 % HDP, pro dlouhodobý plán vychází 24,77 % místo původních 24 %. Při kombinování zdrojů neodvozujeme vládní spotřebu ze zbytku po odečtení spotřeby domácností a úspor, protože může zahrnovat přeshraniční příjmy. U dvou vstupů z nové edice PWT je váha nové hodnoty vůči neutrální úrovni poloviční. Obě váhy jsou parametry modelu.

- **Národní účty.** Ve statistikách OSN se podíly počítají z běžných dolarových cen jedné země a roku, včetně neziskových institucí sloužících domácnostem. Růst se počítá samostatně ze stálých cen. U Tchaj-wanu jsou zdrojem podílů řady PWT `v_c`, `v_gfcf` a `v_gdp`, zdrojem růstu je MMF. Původní meze poptávky ve hře platí i při spotřebě přesahující HDP nebo vysokém dovozu investičních statků. Pět záporných měr úspor se v datech uchovává se znaménkem. Do výpočtu dlouhodobých zdrojů vstupuje za daný rok nula.
- **Banky.** Úvěry bank jsou užší ukazatel než celkový soukromý úvěr. Jsou náhradním měřítkem pro země, které širší řadu nemají. Přednost má WDI za rok 2000, poté GFDD za roky 1997–2000. Model nadále přepočítává podíl úvěrů na simulovanou část portfolia. Poměr kapitálu k aktivům v Moldavsku byl 30,6 %. Při podílu vkladů 69 % zbývá na jiné financování 0,4 % aktiv.
- **Měnové rady.** Pro státy s pevným kurzem a [měnovou radou](../../data/catalogs/exchange-arrangements-1999.json) se při vyčerpání rezerv rozlišuje tíseň veřejného rozpočtu a ohrožení důvěry v měnu. K opuštění parity je vedle původních podmínek třeba odliv kapitálu nad 0,35 nebo pokles důvěry pod 0,5 na modelových škálách 0 až 1.
- **Práce a produktivita.** Pro Bolívii, Kosovo a Moldavsko se skutečně odpracované hodiny týdně násobí 52 a dělí 12. PWT 11 doplňuje úroveň produktivity Albánie a Salvadoru. Výdaje na výzkum bereme z posledního dostupného roku 1997–2000.
- **Příjmy.** Z WDI se přijímá nejnovější úplná pětice za roky 1995–2000 s doloženým příjmovým šetřením. Průzkumy spotřeby a šetření pouze ve městech jsou vyřazeny. Váhy se při měsíčním výpočtu normalizují. Reakce na změny zaměstnanosti, transfery, mzdy, daně a sociální mobilitu zůstávají modelové. Rozdělení nemění celkovou sumu příjmů.

## Obnovení katalogu

Spustit `python scripts/opening-economy.py <adresář>` s nainstalovaným `openpyxl` a číselníkem ISO 3166-1 z balíčku `iso-codes`. Následující soubory patří do vstupního adresáře. Veřejné databáze mohou později starší roky revidovat.

| Soubor | Zdroj | Použité řady |
|---|---|---|
| `un2.xlsx`, `un6.xlsx` | OSN [běžné ceny](https://unstats.un.org/unsd/amaapi/api/file/2), [stálé ceny](https://unstats.un.org/unsd/amaapi/api/file/6) | HDP, spotřeba domácností, tvorba fixního kapitálu |
| `pwt11.xlsx`, `na11.xlsx` | [Penn World Table 11](https://doi.org/10.34894/FABVLR), [data](https://dataverse.nl/api/access/datafile/554105), [národní účty](https://dataverse.nl/api/access/datafile/554022) | `ctfp`, národní účty |
| `wdi.zip` | [World Development Indicators](https://databank.worldbank.org/data/download/WDI_CSV.zip) včetně poznámek | `FD.AST.PRVT.GD.ZS`, `NY.GNS.ICTR.ZS`, `GB.XPD.RSDV.GD.ZS`, pět řad `SI.DST.*.20` |
| `gfdd.zip` | [Global Financial Development](https://databank.worldbank.org/data/download/GFDD_CSV.zip) | `GFDD.DI.01`, `GFDD.SI.02`, `GFDD.SI.03` |
| `hours.csv` | [ILOSTAT](https://rplumber.ilo.org/data/indicator/?id=HOW_TEMP_SEX_ECO_NB_A) | Obě pohlaví, všechna odvětví, roční průměr |
| `saving.csv` | [MMF WEO 9.0.0](https://api.imf.org/external/sdmx/2.1/data/IMF.RES,WEO,/.NGSD_NGDP.A?startPeriod=2000&endPeriod=2000) | `NGSD_NGDP`, hlavička HTTP `Accept: application/vnd.sdmx.data+csv;version=2.0.0` |
| `growth.json` | [MMF WEO](https://www.imf.org/external/datamapper/api/v1/NGDP_RPCH) | `NGDP_RPCH` |

[Kontrola příjmů po začátku hry](world-living.md) je oddělená od výchozích vstupů.

## Ověření v simulaci

Při prvním přímém převzetí všech poměrů překročilo sedm zemí aspoň jednu z dosavadních mezí pro rok 2004. Zkoušky s pětinovou a třetinovou vahou doplněných výdajových podílů ukázaly nižší medián chyby růstu v letech 2003 i 2004 při třetinové váze. V Džibutsku dál spouštěly samotné rozpočtové potíže po vyčerpání rezerv opuštění pevného kurzu. Po zohlednění měnové rady zůstal kurz 177,721 DJF/USD. Za pět let se odchylka kumulativního růstu Džibutska proti skutečnosti dostala na −5,88 procentního bodu. Účetní test dále zachytil zápornou částku řádu 10⁻¹⁵ po odvedení celého zisku na daních. Zbytek zisku je nyní zdola omezen nulou.

Medián absolutní chyby v roce 2004 při nastavení náhody 2000 vychází z týchž referencí před změnou i po ní. Starší simulace z revize `6b7a835` byla pro toto porovnání znovu vyhodnocena včetně devíti dalších zemí v příjmech.

| Ukazatel | Zemí | Před | Po |
|---|---:|---:|---:|
| Růst reálného HDP | 194 | 5,03 p. b. | 5,15 p. b. |
| Dluh vůči HDP | 179 | 11,78 p. b. | 11,41 p. b. |
| Vývoz | 159 | 19,41 % | 19,10 % |
| Dovoz | 159 | 19,45 % | 19,13 % |
| Měnový kurz | 175 | 20,09 % | 19,83 % |
| Reálná spotřeba na osobu | 191 | 6,22 % | 6,50 % |
| Reálný příjem na osobu | 38 | 3,76 % | 4,02 % |
| Výkon na zaměstnaného | 171 | 5,76 % | 5,83 % |

Hlavní běh splnil všech 1 790 limitů pro jednotlivé země i původní limity světových mediánů. Žádné referenční meze se neměnily. Při nastaveních náhody 2000 a 42 proběhlo všech 60 měsíců bez porušení účetních podmínek. Přísnější [přehled meziročních změn](world-ensemble.md) označil ve dvojici běhů 318 pohybů oproti původním 312, nejčastěji u dluhu, inflace a kurzu. Jde o výběr k dalšímu prověření. U zemědělských ekonomik nadále vycházejí nízké rezervy a u ostrovů nízký dluh. Výsledek se týká období 2000–2004.
