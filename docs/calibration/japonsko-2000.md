# Japonsko ve World 2000

Všechny změny se vyhodnocují v běžné simulaci. Rozšíření věkové struktury
a finančních účtů využívají také Jižní Korea, Itálie a Německo. Energetické
rezervy a dlouhé smlouvy na LNG využívá také Jižní Korea.

## Obyvatelstvo a práce

- Katalog [47 prefektur](../../data/catalogs/japan-2000.json) doplňuje původní
  prefekturní HDP a obyvatelstvo. Z [japonských sčítání 1995 a 2000](https://www.stat.go.jp/data/nenkan/74nenkan/zuhyou/y740203000.xlsx)
  pochází průměrná roční změna vypočtená jako pětina relativního rozdílu.
  Údaj za rok 2005 je jen pro srovnání.
- Odvětvové zaměření, relativní intenzita výzkumu, pracovní doba, míra
  ekonomické aktivity, regionální nezaměstnanost a zemědělské váhy jsou
  modelové odhady. Kalibrace zachovává celostátní pracovní sílu i zaměstnanost.
  Místní výdělek, dostupnost bydlení a veřejných služeb ovlivňují stěhování.
- Počáteční podíl volných bytů vychází z přibližně 11,5 % pro Japonsko
  na konci 90. let. Výchozí rozdíly 7,5–16 % závisejí na vývoji počtu
  obyvatel. Vylidňování zvyšuje náklady na dostupnost místních služeb.
  Pracovní doba a bydlení mění regionální váhy porodnosti. Jejich průměr
  se následně přepočítá na národní úroveň.
- Věk 0 až 84 let se uvnitř pětiletých skupin sleduje po ročnících.
  Na začátku a při načtení starší pozice se použije rovnoměrné rozdělení.
  Poslední otevřená skupina zahrnuje věk 85 a více let. Úmrtí a migrace
  upravují složení skupin. Výsledný počet osob se každý měsíc vyrovná na
  součet za zemi. Narození a úmrtí v [japonské ročence](https://www.stat.go.jp/data/nenkan/74nenkan/zuhyou/y740216000.xlsx)
  mají odlišné vymezení občanství než rezidenti v simulaci.
- Zvyšování podílu seniorů mění úmrtnost, využití péče, kapacitu škol při
  úbytku žáků a penzijní náklady. Při neobsazených místech se mohou vracet
  do práce i příjemci penze. V Japonsku a Koreji vláda s dostatečnou podporou
  může postupně posunout věk odchodu do penze až o dva roky, s dopadem na
  svou popularitu. Jde o simulovanou reakci vlády.

## Dluh, banky a podniky

- Dluhopisy se dělí mezi zahraničí, domácí banky, penzijní fondy, pojišťovny,
  centrální banku a ostatní domácí držitele. Daňové příjmy se při nákupech
  centrální bankou nemění. Zahraniční držba a měna závazku jsou oddělené.
  Pro Japonsko používáme na začátku odhady 3,5 % v zahraničí, 0,2 % v cizí
  měně a 7,5 % domácí držby v centrální bance. Podíly domácích investorů
  jsou odvozené z úspor, stáří a finančního napětí. Nejde o individuální
  rozvahy institucí. Hrubý dluh srovnáváme s [MMF](https://www.imf.org/external/datamapper/GGXWDG_NGDP@WEO/JPN).
- Čistý dluh odečítá veřejná finanční aktiva. Jejich počáteční poměr k HDP
  odhadujeme na 60 % v Japonsku, 32 % v Koreji, 14 % v Itálii a 21 % v Německu.
  Další pohyb vychází ze změny hotovosti. Japonské dodatečné transfery
  na péči a podporu příjmů mají základ 4,3 % referenčního produktu plus
  cyklickou složku do 1,2 %. Při vysokém zadlužení se omezují.
- Záporná očekávaná inflace vede k odkladu nákupů. Slabá poptávka,
  problémové úvěry, zadlužení podniků a přesun výroby do zahraničí tlumí
  investice. Posílení jenu mění konkurenceschopnost vývozu. Parametry odepisování
  a ozdravení úvěrů jsou odhady inspirované [údaji FSA](https://www.fsa.go.jp/news/newse/e20040730-1.html).
- [Režim měnového uvolnění](https://www.boj.or.jp/en/mopo/mpmdeci/mpr_2001/k010319a.htm)
  vyžaduje dostupnou meziroční inflaci, nízkou sazbu, nízká inflační
  očekávání a slabou aktivitu. Objem nákupů je omezen domácí držbou.
  [Jednodenní sazba](https://fred.stlouisfed.org/series/IRSTCI01JPM156N)
  slouží jako orientační srovnání měnové sazby.

## Volby

- Historický katalog uchovává volby 1996. Pro leden 2000 nahrazuje staré
  rozložení 500 křesel odhad klubů po zániku Nové hranice. Dubnové rozdělení
  liberálů převádí 18 křesel k nové konzervativní straně.
- [Volby roku 2000](http://archive.ipu.org/parline-e/reports/arc/2161_00.htm)
  mají 300 obvodních a 180 poměrných mandátů. Dva samostatné hlasy používají
  shodnou účast. V 11 blocích se listiny dělí podle D’Hondta. Kandidátní
  hlas ovlivňuje spolupráce LDP a Kómeitó, místní organizace a přitažlivost
  lídra. Rozdělení obvodů uvnitř prefektur je aproximované. Pro první volby
  jsou odhadnuté stranické základny použity společně s aktuální podporou.
  Pozdější volby reagují na vývoj simulace.
- Model mění počet křesel po reformách. Horní komora se obměňuje přibližně
  po polovinách každé tři roky od července 2001. Vnitřní frakce, skandály,
  změna předsedy vládní strany a předčasné volby ovlivňují složení vlády.

## Energie, zásobování a rizika

- Odhadované váhy poptávky a výroby podle zdroje pokrývají 46 prefektur.
  Okinawa má oddělenou bilanci. Přenos Hokkaidó–Honšú má limit 600 MW,
  od roku 2019 pak 900 MW. Převody mezi 50 a 60 Hz používají aproximaci
  900, 1 000, 1 200 a 2 100 MW pro počátek, roky 2006, 2013 a 2021.
  Převod na TWh zohledňuje počet dní. Jde o zjednodušenou síť bez jednotlivých
  vedení a přesných hranic uvnitř prefektur.
- Záložní výroba spotřebuje dostupné zásoby plynu a ropy, respektuje odstávky
  a výkon. U LNG mají nové dlouhé smlouvy modelovou dobu deseti let.
  Výrobu porovnáváme s řadou [OWID](https://github.com/owid/energy-data/blob/master/owid-energy-data.csv).
- Zemětřesení, tsunami, sopky a sezónní tajfuny používají [společný světový model](disasters.md), který odhaduje četnost
  a závažnost. Zásah je reprodukovatelný podle měsíce a náhodného semene.
  Škody snižují výrobu a kvalitu dopravy, zasahují dodavatele a důvěru ve vládu.
  Pojistnou rezervu kryjí úspory obyvatel a část hotovosti podniků. Plnění je omezené její
  výší a urychluje opravy. Historické katastrofy se nevynucují.
- Potraviny zůstávají jednou komoditou. Při zahájení pokrývá domácí produkce
  40 % roční poptávky. Část výroby je průběžná, sklizeň má dvě sezónní špičky.
  Podíl domácí produkce se liší podle prefektury. Úbytek pracovníků může
  kompenzovat mechanizace. Pro dovoz jsou navíc dostupné rezervní trasy,
  které se dělí o skutečnou kapacitu přístavů.

## Ověření a opakování měření

Oba běhy používají scénář `00-world.json` od ledna 2000, denní krok
a zapnuté události. První běh pokračuje do uzávěrky prosince 2019.
Výstup za dvanáct zemí zahrnuje prvních pět let. Z kořene repozitáře
lze zopakovat měření na aktuální verzi následujícími příkazy.

```sh
dotnet run -c Release --file scripts/japan-audit.cs -- 20 2000
dotnet run -c Release --file scripts/japan-audit.cs -- 5 2027
```

[Porovnání roku 2004](japonsko-2004.csv) obsahuje pro každý běh původní
stav po úpravách Dánska, nový stav a dostupná historická data. Růst je
kumulativní od ročního HDP 2000. Populace je za červen, dluh a struktura
obyvatel ke konci roku. Nezaměstnanost a dožití jsou průměry měsíčních
výsledků. Historické řady [Světové banky](https://data.worldbank.org/country/japan)
jsou NY.GDP.MKTP.KD, SP.POP.TOTL, SP.POP.65UP.TO.ZS, SL.UEM.TOTL.ZS
a SP.DYN.LE00.IN.

| Japonsko v roce 2004 | Původní běh 2000 | Nový běh 2000 | Nový běh 2027 | Historie |
|---|---:|---:|---:|---:|
| Růst reálného HDP od roku 2000 v % | 5,80 | 6,98 | 7,61 | 3,91 |
| Nezaměstnanost v % | 4,11 | 4,68 | 4,49 | 4,73 |
| Hrubý veřejný dluh v % HDP | 129,07 | 141,61 | 140,50 | 148,80 |
| Podíl obyvatel 65+ v % | 20,37 | 20,01 | 20,01 | 19,62 |
| Výroba elektřiny v TWh | 1 082,72 | 1 130,40 | 1 140,51 | 1 121,19 |
| Nedodaná elektřina v % poptávky | 2,894 | < 0,001 | 0,002 | — |

Za obě varianty událostí a dvanáct zemí klesá průměrná absolutní odchylka
nezaměstnanosti z 0,94 na 0,88 procentního bodu. U dluhu se pro dostupné
dvojice snižuje z 6,98 na 5,79 bodu. U růstu se zvyšuje z 1,69 na 1,73 bodu
a u dožití z 0,80 na 0,86 roku. Dvě hodnoty semene nestačí k určení
obvyklého rozpětí výsledků.

### Dlouhodobá kontrola

[Vývoj Japonska po jednotlivých letech](japonsko-2000-2019.csv) ukazuje
první přirozený úbytek v roce 2006. Ve stejném roce vrcholí pololetní
stav populace ve hře na 128,22 milionu. Ve srovnávané řadě WDI je maximum
128,07 milionu až v roce 2010. V roce 2019 vychází 123,89 milionu oproti
126,63 milionu, ale podíl seniorů je blízký historické hodnotě
(28,85 % oproti 28,63 %).

Největší odchylku má ke konci sledování hrubý dluh, 153,12 % HDP oproti
206,30 %. Přetrvává také rychlejší přirozený úbytek. Výroba v roce 2019
dosahuje 1 098,66 TWh oproti 1 047,40 TWh. Největší nepokrytá část roční
poptávky po elektřině je 1,30 % v roce 2012. V letech 2015–2017 se vyskytly
měsíce s nedostatkem potravin, v nejhorším z nich 11,45 % poptávky. Je potřeba
dál prověřit dostupnost dovozu při souběhu špatných sklizní a omezené přepravy.
Simulace se po roce 2004 nesnaží reprodukovat jednotlivé historické krize.
