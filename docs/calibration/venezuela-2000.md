# Venezuela a další producenti ropy ve World 2000

## Rozsah a vstupy

Ropný účet používají Venezuela, Ekvádor, Kolumbie, Mexiko, Nigérie, Angola,
Alžírsko, Írán, Kazachstán a Saúdská Arábie. Norsko a Rusko slouží
v ověření jako srovnávací země. Obchodní vazby mohou změnit výsledky
i tam, kde tento účet nevzniká. Starší uložené hry ho založí při další
měsíční uzávěrce. Nové regionální váhy a volební kalendář patří do
výchozího scénáře.

- [WDI, zaměstnanost v průmyslu](https://data.worldbank.org/indicator/SL.IND.EMPL.ZS)
  uvádí pro Venezuelu v roce 2000 podíl 22,989 %. [Řada přidané hodnoty](https://data.worldbank.org/indicator/NV.IND.TOTL.ZS)
  má v tomto období nuly. Pro produkci 24 hlavních regionů používáme odhad
  37 %. Regionální váhy příjmů, aktivity, nezaměstnanosti, technologií a
  odvětví jsou modelové. Normalizace zachovává celkový HDP, pracovní sílu
  a počet zaměstnaných. Dvě malá ostrovní území zůstávají mimo přerozdělení.
- Váhy 0,154 a 0,009 v katalogu obchodu jsou kalibrované parametry objednávek
  a nabídky po oddělení energetiky a dalších trhů. Pozorované toky pocházejí
  z platební bilance [dovozu](https://data.worldbank.org/indicator/BM.GSR.GNFS.CD)
  a [vývozu](https://data.worldbank.org/indicator/BX.GSR.GNFS.CD)
  v souboru [iran-2004.csv](iran-2004.csv). V roce 2000 dosáhly 21,30 a
  34,71 miliardy USD. Neúplné národní účty zde nelze číst jako nulový obchod.
- Zdravotní péče vychází z reálného financování, personálu, dostupnosti léčiv
  a poptávky. Stát nese výdaje na průběžnou indexaci. Počáteční střední délka
  života a orientační tempo změny vycházejí z [WDI](https://data.worldbank.org/indicator/SP.DYN.LE00.IN).
  Vývoj ovlivňují přístup k péči, epidemie, nedostatek potravin a škody.
- Historické mandáty a seznamy stran vycházejí z katalogu shromáždění,
  [IPU](https://data.ipu.org/parliament/VE/VE-LC01/) a volebních podkladů
  scénáře. [Ústava z roku 1999, článek 230](https://www.oas.org/dil/esp/constitucion_venezuela.pdf)
  zavádí šestiletý mandát. Přechodné období od roku 1999 se do nového limitu
  nezapočítává. Počáteční váhy kandidátů a stran jsou odhady. Volební den
  30. července 2000 je pevný, mandáty vycházejí ze simulace.
- Energetické objemy používají [OWID](https://github.com/owid/energy-data).
  Rozdělení ropy na lehkou, těžkou a extra těžkou, náklady, intenzita obnovy,
  zranitelnost institucí a potřebný podíl ředidel jsou odhady. Pro Venezuelu
  jsou výchozí podíly 40 %, 39 % a 21 %. Kontext poskytuje
  [přehled EIA](https://www.eia.gov/international/analysis/country/VEN).

## Účetní a fyzické vazby

Měsíční účet oceňuje těžbu v milionech USD po úpravě za kvalitu.
Náklady, hrubý nárok státu, reinvestice a zůstatek dávají dohromady
hodnotu těžby. Zůstatek může být záporný. Hrubý nárok používá stejnou
sazbu jako regionální předpis. Skutečné inkaso závisí na výběru daní.
Veřejné dividendy jsou součástí tohoto inkasa. Stabilizační fond může
odložit pouze skutečný přebytek. Účet nevytváří druhý zdroj peněz
ani další zásobu vytěžené ropy.

Nedostatek investic snižuje údržbu a kapacitu. Dostupnost ředidel a dílů
je odvozená z dovozu vstupů a přístupu k devizám. Směs ovlivňuje využití
rafinerií. Tři jakosti využívají společný fyzický trh a přepravu.
Výpadky proudu omezují těžbu i zpracování. Ve Venezuele lze vodu mezi
měsíci uložit a uvolnit, maximálně do objemu čtvrtiny výchozí roční výroby
z vody. Nedostupnost paliv omezuje přepravu potravin. Podpora cen elektřiny
a paliv vstupuje do veřejných transferů. Léčiva a neformální trh jsou indexy
dostupnosti a tlaku, bez samostatného skladového hospodářství.

Polarizace a měnový tlak zvyšují riziko stávky. Po dohodě běží ochranná
lhůta a ztráta odborníků může přetrvávat. Podíl státu se mění postupně.
Riziko snižuje zájem investorů a příjmy z ropy vytlačují část ostatního vývozu.
Financování centrální bankou je podíl nově vypůjčených peněz omezený schodkem.
Měnová unie a země používající cizí hotovost nemohou tímto mechanismem
emitovat peníze. Ekvádor od první měsíční uzávěrky následuje dolarovou
sazbu. Pro starší smlouvy se vykazuje v původních jednotkách při konverzi
25 000 sucre za USD. Také referenční řada WDI v USD je převedena tímto
poměrem. Přechod během roku 2000 je zjednodušený.
Přepočet vysokých nominálních hodnot po třech nulách se týká ekonomického
panelu. Účetní kniha, smlouvy a historická data zůstávají v původních jednotkách.

Migrační tlak mění poptávku po konkrétních trasách i zbytkovou část
celostátního salda. Ubytování, povolení a dostupná populace dále omezují
skutečný přesun. Odchody a návraty využívají společnou evidenci diaspory,
kvalifikovaných pracovníků, remitencí a integrační zátěže.

## Ověření

Z kořene repozitáře lze spustit stejnou sadu denních kroků a vypsat
měsíční uzávěrky ve formátu JSON Lines. Kontroly v každé uzávěrce hlídají
bilanci paliv, objem jakostí a rozdělení hodnoty těžby.

```sh
dotnet run -c Release --file scripts/venezuela-audit.cs -- 2000
dotnet run -c Release --file scripts/venezuela-audit.cs -- 2027
dotnet run -c Release --file scripts/venezuela-audit.cs -- 2000 --shock
```

[Roční srovnání](venezuela-2004.csv) obsahuje pět let pro 12 zemí,
denní kroky World 2000 s událostmi a dvěma semeny 2000 a 2027 před úpravou
a po ní. Zátěžová dvojice používá semeno 2000 a jednorázově snižuje
kapacitu venezuelské těžby na polovinu na začátku ledna 2002. Další
vývoj je spontánní. Prvních 24 měsíců se v každé dvojici musí shodovat.

Růst porovnává roční reálný HDP s rokem 2000 v témže běhu. Populace je
v milionech ke konci června, stavy rezerv ke konci prosince. Peněžní
toky jsou v miliardách USD za rok, energie v TWh, počty lidí v osobách.
Kurz používá místní jednotky za USD, pro původní VEB je řada WDI násobena
tisícem. Inflace je průměr dostupných meziročních změn, pro Venezuelu je
referencí [WEO](reference-doplneni-2000.csv). Prázdná pole znamenají
chybějící srovnání. Část ukazatelů sloužila i ke kalibraci.

## Výsledky pro Venezuelu

| Ukazatel v roce 2004 | Před úpravou | Po úpravě | Historie |
|---|---:|---:|---:|
| Reálný HDP proti roku 2000 | +22,31 % | +1,69 % | +2,93 % |
| Nezaměstnanost | 14,01 % | 14,88 % | 15,07 % |
| Dovoz v mld. USD | 9,67 | 18,45 | 21,52 |
| Vývoz v mld. USD | 37,12 | 40,01 | 40,78 |
| Rezervy bez zlata v mld. USD | 30,49 | 17,49 | 18,38 |
| Průměrný kurz VEB/USD | 1 078 | 1 835 | 1 891 |
| Inflace | 24,88 % | 26,90 % | 21,70 % |
| Střední délka života | 63,10 | 72,74 | 72,75 |

Ve druhém běhu vychází růst za čtyři roky na 7,14 %. V základním běhu
se stávka objevila v červnu 2002, ve druhém v listopadu 2000.
V prosinci 2004 pokrývá zdravotnictví v základu 58,52 % poptávky při vážení
výchozí populací regionů, dříve 37,79 %. Zátěžový scénář dává v roce 2004
migrační saldo −376 716 lidí proti −16 869 v základu. Jde o test citlivosti.
Pro velikost tohoto hypotetického přesunu není k dispozici pozorovaný protějšek.

Kontrola zahrnuje 2 160 měsíčních pozorování ve třech nových bězích.
U všech souhlasí fyzické bilance paliv a u všech deseti producentů také
rozdělení hodnoty těžby. Mezi zbývající odchylky patří příliš vysoká
venezuelská inflace v roce 2004, slabý dovoz při zotavení a nadhodnocená
nezaměstnanost v Kolumbii. Dvě semena nestačí pro odhad četnosti krizí.
