# Vlastnictví, domácnosti a plánování

## Rozsah

Model pracuje s agregáty v patnácti odvětvích. Soukromé, veřejné, družstevní a společné podíly dávají v každém odvětví 100 %. Zahraniční účast je část soukromého podílu. Smíšená účast vyjadřuje míru souběhu veřejného a soukromého kapitálu. Jednotlivé akciové společnosti, rodiny a jejich dědická řízení hra neeviduje.

Pravidla pro běžící hru jsou společná všem státům včetně nových. Identifikátory zemí se používají při načítání výchozích údajů a při výběru experimentů v CLI. Žádné budoucí pozorování nevstupuje do rozhodování vlády.

## Výchozí stav

- Katalog `access-2000.json` obsahuje 19 profilů s explicitními podíly a intenzitou plánování. Zbylých 181 záznamů scénáře před sjednocením historických území doplňuje `ownership-2000.json`. Čísla udávají procentní body. V řádku je uveden soukromý průmysl, soukromé služby a družstevní podíl. Zbytek je veřejný.
- U 55 profilů využíváme nejnovější dostupný pár ukazatelů Světové banky z let 1997–2000. Jde o [soukromou tvorbu fixního kapitálu](https://data.worldbank.org/indicator/NE.GDI.FPRV.ZS) dělenou [celkovou tvorbou fixního kapitálu](https://data.worldbank.org/indicator/NE.GDI.FTOT.ZS) ve stejném roce. Tok investic je pouze nepřímá informace o stavu vlastnictví. Poměr má proto váhu 32 % při stanovení průmyslového podílu.
- Pro dalších 98 záznamů je základem modelový odhad podle soukromých úvěrů k HDP z katalogů `opening-calibration-2000`, `opening-economy-2000` a `opening-economy-completion-2000`. Zahrnuje i původní odhady podle srovnatelných ekonomik. Při podílu úvěrů c omezeném na 0–1 vychází průmyslová základna na 0,6185 + 0,19 c. Služby vycházejí na 0,4158 + 0,49 násobku výsledného průmyslového podílu. Družstva mají 3 až 5 %. Zaokrouhlujeme na celé procentní body.
- U 28 strukturních profilů jsou podíly ruční předpoklady pro rok 2000. Vyžadují další ověření proti odvětvovým rozvahám. Zejména zahraniční účast, družstva a společné podniky jsou modelované.
- Při otevření portfolia mají vyšší státní účast energetika, těžba, doprava a finance. Ostatní odvětví vyrovnají rozdíl v rámci průmyslu a služeb. V každém z těchto dvou celků mají odvětví pro výpočet podílu stejnou váhu. Kapitálový účet pro převody oceňuje každou větev patnáctinou hodnoty produktivního kapitálu. To je zjednodušení zejména pro těžební ekonomiky.

## Měsíční uzávěrka

1. Strategii podmiňují pravomoci vlády, schválení a politický kapitál. Právní režim se může lišit od skutečné intenzity řízení výroby. Politická soutěž nemá automaticky klesnout při zvýšení veřejného vlastnictví. Roční změny podílů podle jiných reforem se rozloží podle dostupného kapitálu jednotlivých odvětví.
2. Cíle plánu se obnovují po jednom až pěti letech. Během období se částečně přizpůsobují poptávce. Priority působí na rozdělení investic a vstupů. Nedostatek personálu, kapitálu a energie omezuje skutečný výstup. Zásoby, příděly, neformální směna, náklady čekání a zkreslení hlášení jsou oddělené mechanismy. Výpadek plnění cíle není měřítkem hladu.
3. Ztráty, řízení podniku a veřejné záchrany ovlivňují zánik podniků, přezaměstnanost a výkonnost. Záchrana se platí z disponibilní hotovosti a vstupuje do podnikového účtu. Nákup a prodej podílů převádí hotovost mezi státem a obyvateli. Změna držitele sama o sobě nezvyšuje produktivní kapitál.
4. Výnosy družstev se rozdělují ze stávajících disponibilních příjmů. Koncentrace bohatství, mezigenerační persistence, dostupnost bydlení a veřejných služeb, vyjednávání odborů, stávky a mobilita se přenášejí do rozdělení příjmů, mezd, zdraví a politické podpory. Jde o indexy a souhrnné toky.
5. Prudké převody, vyvlastnění a uvolnění cen nesou riziko odlivu kapitálu, koncentrace, odporu a propouštění. Při ztrátě podpory může kabinet opatření stáhnout. Restituční nároky se vedou jen proti zůstatku vyvlastněného majetku. Při odvolání plánu se již převedený majetek automaticky nevrací.
6. Přehled země zobrazuje souhrn. Program v Kanceláři vlády obsahuje odvětví, hlášenou a skutečnou výrobu, roční historii a ovládání strategie.

## Postup ověření

Každé semeno má jeden společný kontrolní svět pro devět pozorovaných ekonomik a tři nezávislé světy s reformou. V každém z nich se od 1. ledna 2000 do 1. ledna 2026 provádějí všechny dny metodou `WorldEngine.Advance(world, true)`. Politika se nastaví jednou při založení experimentu. Hra dále řeší financování, odpor, politické změny a případné ukončení sama. Srovnávací řady pro Španělsko a Česko jsou součástí kontrolního světa.

```sh
dotnet build src/WorldSim.Cli -c Release
mkdir -p results
for seed in 193 827; do
  for variant in base CZE CUB ESP; do
    dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll production-audit \
      data/scenarios/00-world.json "$seed" 312 "$variant" >"results/$seed-$variant.csv"
  done
done
python3 scripts/production-calibration.py results
```

Volitelný argument `--references ADRESÁŘ` očekává soubory v původním formátu JSON z World Bank API v2, pojmenované podle indikátoru s příponou `.json`. Používají se [Gini](https://data.worldbank.org/indicator/SI.POV.GINI), [nezaměstnanost](https://data.worldbank.org/indicator/SL.UEM.TOTL.ZS), [HDP na obyvatele ve stálých cenách](https://data.worldbank.org/indicator/NY.GDP.PCAP.KD) a [inflace](https://data.worldbank.org/indicator/FP.CPI.TOTL.ZG). Historické srovnání zahrnuje jen dostupné dvojice za stejné roky. U reálného HDP na obyvatele srovnává meziroční růst z ročních průměrů. Gini z pěti skupin příjmů podhodnocuje rozdíly uvnitř skupin. Výsledky tří hypotetických změn se poměřují s kontrolou stejného semene.

## Pilotní kalibrace

V prvních 24 měsících se semenem 193 byla střední absolutní chyba Giniho koeficientu na devíti dostupných dvojicích 12,52 bodu. Příjmové kvintily z průzkumů už zahrnovaly přerozdělení. Model k nim znovu přidával absolutní vliv transferů i přímých daní. U těchto průzkumů se proto upravuje pouze sklon rozdělení a zaměření příjmů družstev. Výběr daní v účetnictví zůstává zachován.

Stejných devět dvojic po opravě vykazuje průměrnou absolutní chybu 3,96 bodu. Historické srovnání samotných kontrolních světů lze opakovat přepínačem `--baseline-only`.

V českém pilotu nebyla volná hotovost na změnu vlastnictví. Ve finálním hypotetickém scénáři je proto výslovně povoleno i financování pětiletými dluhopisy. Při souběhu pomoci podnikům s odkupem je hotovost přislíbená na pomoc odečtena před výpočtem potřebné emise. Vysoká účast státu ve strategických odvětvích při současné významné tržní koordinaci nově připouští smíšený systém.

Ve španělském pilotu nebyl převod do družstev omezen finanční kapacitou pracovníků. Po devíti letech tak družstva držela prakticky všechna aktiva. Po opravě je objem odkupu omezen nabídkou domácích vlastníků, jedním procentem dostupných úspor a 8 % měsíčního objemu mezd odvětví při postupném převodu (16 % při rychlém). Zahraniční kapitál a nevyřízené restituční nároky se nenabízejí. U prodeje státního podílu je protistranou státní pokladna, prodej soukromého podílu přesouvá peníze uvnitř domácností. Oba španělské běhy se spouštějí se změněným pravidlem od začátku.

## Kalibrace za roky 2000–2025

V první sérii rostla v Číně i Vietnamu míra plánování bez ohledu na podíl soukromých firem a jejich vazby na obchod. Průměr za rok 2025 dosáhl v Číně 70,33 a 69,76 % a ve Vietnamu 71,24 a 72,35 %. V obou zemích vedla obě semena k přechodu na centrální plánování. Při každoročním rozhodování kabinetu teď roste vliv soukromé výroby s otevřeností trhů a klesá s rozsahem přídělů. Toto pravidlo se uplatní v každé zemi s dostatečnou mírou plánování, pokud reformu právě neřídí hráč.

V tabulce je vždy první semeno 193 a druhé 827. Podíly v procentech jsou měsíční průměry za rok 2025 po opravě. Klasifikace je stav při uzávěrce roku. Při kontrole světů k 1. lednu 2026 zůstalo všech 3 470 regionů, počet států se z výchozích 198 změnil na 202 a 205.

| Pozorovaná ekonomika | Míra plánování | Veřejný podíl v průmyslu | Družstva v průmyslu | Uspořádání |
|---|---:|---:|---:|---|
| USA | 0 / 0 | 5,14 / 4,61 | 2 / 2 | tržní |
| Švédsko | 0 / 0 | 11 / 11 | 6 / 6 | sociální demokracie |
| Čína | 48,29 / 47,85 | 53,94 / 53,52 | 8,71 / 8,71 | smíšené |
| Vietnam | 52,62 / 54,91 | 56,31 / 58,68 | 9,23 / 9,23 | smíšené |
| Kuba | 80,54 / 81,77 | 78,41 / 77,34 | 12,09 / 12,09 | centrálně plánované |
| KLDR | 96 / 96 | 85,56 / 85,52 | 12,74 / 12,74 | centrálně plánované |
| Bělorusko | 52,91 / 41,98 | 51,34 / 40,57 | 10,27 / 10,27 | smíšené / tržní |
| Rusko | 0 / 0 | 35 / 35 | 4 / 4 | tržní |
| Venezuela | 0 / 0 | 41 / 41 | 3 / 3 | tržní |

### Srovnání s historickými řadami

Počet párů zahrnuje obě semena. Jedno skutečné pozorování se tedy porovnává se dvěma simulovanými hodnotami. Chyby jsou v procentních bodech, Gini na škále 0–100. Nezaměstnanost se přibližuje doplňkem modelové míry zaměstnanosti. Růst reálného produktu předpokládá dostupnost dvou sousedních let. U inflace se vyžaduje všech dvanáct meziročních hodnot.

| Ukazatel | Páry | Průměrná absolutní chyba před úpravou ročních reforem | Po úpravě | Medián absolutní chyby po úpravě |
|---|---:|---:|---:|---:|
| Gini | 254 | 3,86 | 3,87 | 4,13 |
| Nezaměstnanost | 468 | 3,38 | 3,42 | 2,13 |
| Růst reálného HDP na obyvatele | 398 | 3,97 | 4,08 | 2,91 |
| Inflace | 332 | 552,05 | 552,05 | 1,86 |

Změna ročních reforem odstranila soustavný posun obou asijských smíšených ekonomik k centrálnímu plánování. Mírně se přitom zhoršila průměrná shoda prvních tří makroekonomických řad. Největší mezera ve všech čtyřech ukazatelích připadá na Venezuelu. V roce 2018 má u druhého semene model inflaci 5,77 % a historická řada 65 374,08 %. V prvním semeni vyšel pro rok 2019 růst reálného HDP na obyvatele 8,14 % oproti skutečnému poklesu o 25,44 %. Autonomní vývoj zde nevyvolal srovnatelnou měnovou krizi. Extrémní roky zůstávají v souboru a hra jejich průběh nevynucuje.

### Tři hypotetické reformy

Obě série dokončily všech 312 měsíců ve všech osmi světech. V opakované sérii se šest reformních světů spustilo znovu po opravách ročního rozhodování a financování. Jejich kontrolní světy již obsahovaly opravené roční rozhodování. Podmínka pro nákupy na dluh se v kontrolách neuplatňuje, protože nemají zadanou strategii nákupu. Kontrola účetních podílů, přítomnosti všech sledovaných měsíců, konečných hodnot a kladného reálného produktu proběhla bez chyby.

| Strategie od ledna 2000 | Plánování v roce 2025 | Veřejný podíl v průmyslu | Družstva v průmyslu | Rozdíl reálného HDP na obyvatele proti kontrole |
|---|---:|---:|---:|---:|
| Česko, odkupy s pětiletými dluhopisy | 90 / 90 | 38,69 / 41,57 | 5 / 5 | −19,20 % / −17,08 % |
| Kuba, rychlá privatizace všech odvětví | 8 / 8 | 0 / 0 | 12,09 / 12,09 | −1,44 % / −11,07 % |
| Španělsko, postupný odkup zaměstnanci | 12 / 12 | 11,04 / 11,00 | 20,34 / 20,60 | +0,92 % / +2,81 % |

- V Česku podíl veřejného průmyslu v kontrolách činil přibližně 23 a 25 %. Cílová intenzita řízení výroby se mohla zvýšit i při omezeném objemu nákupů.
- Na Kubě zadaný program pokračoval až do prodeje celého státního průmyslu. Družstevní podíly zůstaly zachované. Oba běhy jsou citlivé na vývoj zbytku světa, zejména u reálného produktu.
- Ve Španělsku zůstala v kontrolách družstva na 6 %. V reformních bězích je po opravě financování většina průmyslu i po 26 letech soukromá.

V žádném ze šesti reformních světů nedošlo k automatickému odvolání programu. Tyto běhy proto neověřují četnost politického zvratu. Rozdíly reálného produktu zahrnují následný autonomní vývoj celého světa včetně změn hranic. Ze dvou semen nelze odvodit očekávaný výnos programu ani obecné pořadí hospodářských systémů.
