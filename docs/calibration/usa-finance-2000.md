# USA a vyspělé ekonomiky ve World 2000

## Rozsah a podklady

[Katalog](../../data/catalogs/advanced-2000.json) pokrývá Austrálii, Francii, Itálii, Japonsko, Kanadu, Jižní Koreu, Německo, Spojené království, Spojené státy a Švýcarsko. Brazílie a Mexiko zůstávají srovnávacími zeměmi. Přes mezinárodní obchod se změny mohou projevit i tam.

- [World Development Indicators](https://databank.worldbank.org/source/world-development-indicators) poskytují HDP ve stálých cenách (NY.GDP.MKTP.KD), nezaměstnanost (SL.UEM.TOTL.ZS), rezervy bez zlata (FI.RES.XGLD.CD), vývoz a dovoz (NE.EXP.GNFS.CD, NE.IMP.GNFS.CD) a naději dožití při narození (SP.DYN.LE00.IN). Územní rozsah herních států včetně přidružených území se může lišit od národních statistik.
- [FRED FEDFUNDS](https://fred.stlouisfed.org/series/FEDFUNDS) poskytuje efektivní americkou sazbu. Pro roční srovnání používáme průměr dvanácti měsíčních hodnot. [OWID Energy](https://github.com/owid/energy-data) poskytuje roční výrobu elektřiny.
- Výchozí délka života a obě roční tempa vycházejí z let 2000, 2004 a 2010. Později se přírůstky postupně zmenšují. Rozdíly v dostupnosti služeb, zdravotní zátěži, výživě a škodách ovlivňují jednotlivé regiony. Srovnání délky života měří shodu v kalibračním období.
- Ostatní položky katalogu jsou modelové odhady. ReserveDemand je relativní poptávka po domácí měně, Intervention je podíl tlaku absorbovaný intervencemi, Devolution řídí ponechané příjmy i váhu přerozdělování a Overlap odečítá překryv historického růstu s vlastní dynamikou modelu. Po pěti letech doplňuje růst odvětví jen zbývající prostor pro technologické dohánění a odchylka investic od výchozího podílu.

## Účetnictví a pravidla

1. Běžný účet, čisté přímé investice, čisté rozvojové úvěry, portfolio a intervence dávají dohromady nulu. Kladná intervence znamená prodej rezerv. Další měsíc je možné pro financování dovozu obnovit jen část kladného přítoku, nejvýše 45 % předchozího dovozu. Důvěra a finanční napětí ovlivňují dostupnost peněz.
2. Zahraniční poptávka ovlivňuje cenu a kapacitu další aukce. Podíl zahraničních držitelů se mění postupně při emisích. Zahraniční držba a dluh v cizí měně se sledují zvlášť. Rating zohledňuje obsluhu dluhu, důvěryhodnost, měnovou expozici a problémy se splácením.
3. Přenos sazeb do bankovního financování se řídí měnou. Centrální banky reagují různě na inflaci, výkon a zaměstnanost. U společné měny se aktivita a stav trhu práce váží výkonem členů. Počáteční likvidní úspory domácností odpovídají třem měsícům spotřeby. Běžné nákupy čerpají z úspor postupně.
4. Výroba elektřiny po odečtení přebytků přesouvá přidanou hodnotu ze služeb do energetiky. Odhad 32 USD/MWh omezuje dostupná přidaná hodnota služeb. Výpočet zachovává HDP. Místní příjmy jsou část vybraných daní kryjící místní rozpočet. Přerozdělení je součást už zaúčtovaných veřejných služeb. Saldo regionálních transferů po převodu do společné měny je nulové. Změny zakázek, kvalifikace a útlum tradičních průmyslových oblastí ovlivňují nábor i motivaci ke stěhování.
5. Americký Senát hlasuje po jednotlivých mandátech. K přehlasování veta jsou potřeba dvě třetiny v obou komorách. Říjnové rozpočtové spory mohou vést k provizoriu nebo omezení provozu, s novým jednáním další měsíc. Předpokládané snížení civilního financování činí 1,5 % při provizoriu a 12 % při shutdownu.
6. První prezidentské volby používají výchozí kandidátku. Od dalších voleb se v únoru až červnu rozdělují delegáti. Každá strana používá zjednodušené váhy podle počtu volitelů včetně DC. Skutečná pravidla delegátů obou stran se liší. Simulace uchovává vracející se kandidáty, jejich dosavadní funkci, domovský stát a počet kampaní. Nová jména a politické kariéry jsou simulované.

## Kontrola

Scénář 00-world.json s nastavením EventSeed 2000, denní kroky se zapnutými událostmi. Pro prvních 60 měsíců srovnáváme dvě varianty stejného scénáře s dřívějšími úpravami Indie a Bhútánu. Každá země má stejnou váhu. Reálný růst vychází z ročních součtů, nezaměstnanost a délka života z průměru dvanácti uzávěrek, rezervy z prosincové uzávěrky.

| Průměrná absolutní odchylka | Před úpravou | Po úpravě |
| --- | ---: | ---: |
| Růst reálného HDP 2000–2004, 12 zemí, p. b. | 3,50 | 0,96 |
| Nezaměstnanost 2004, 12 zemí, p. b. | 1,03 | 1,01 |
| Rezervy 2004, 12 zemí, mld. USD | 85,50 | 19,27 |
| Délka života 2004, 12 zemí, roky | 4,36 | 0,15 |
| Meziroční růst USA 2001–2004, p. b. | 4,15 | 0,62 |
| Základní sazba USA 2000–2004, p. b. | 1,62 | 0,64 |

V prosinci 2004 činily americké úspory 1,19 měsíce spotřeby a energetika tvořila 1,01 % měsíčního HDP. Rezervy USA dosáhly 70,23 mld. USD při historických 75,89. V Jižní Koreji zůstaly rezervy nízké (122 proti 199 mld. USD). Německá nezaměstnanost zůstala pod historickou hodnotou (7,84 % proti 10,73 %).

## Delší běh do konce roku 2010

Po 132 měsíčních uzávěrkách činil růst reálného HDP USA proti roku 2000 celkem 26,66 % (WDI 19,11 %). V roce 2008 byl rozdíl ještě 0,56 procentního bodu. V tomto běhu nenastal historický propad roku 2009. V roce 2010 dosáhla nezaměstnanost 5,32 % (WDI 9,63 %) a délka života 78,19 roku (WDI 78,54). Jeden běh neověřuje četnost krizí.

V prezidentských volbách 2004 i 2008 odpovídali všichni nominovaní vítězům primárek svých stran. V letech 2006 a 2007 se po říjnovém provizoriu omezil v listopadu provoz úřadů. V obou případech se plné financování obnovilo v prosinci. Výskyt v této simulaci není odhadem historické pravděpodobnosti.
