# Příjmy domácností, zahraniční vlastnictví a tranzit

Ve Světě 2000 probíhá vyúčtování každý měsíc. Částky v přehledu příjmů jsou v milionech běžných USD za měsíc. Přepočet používá kurz platný na začátku měsíce. Starší uložené pozice získají přehled při nejbližší uzávěrce.

## Práce a obživa

Podíl samostatně výdělečných osob mezi zaměstnanými pochází z [modelového odhadu ILO ve WDI pro rok 2000](https://api.worldbank.org/v2/country/all/indicator/SL.EMP.SELF.ZS?date=2000&format=json&per_page=300). V katalogu `data/catalogs/livelihoods-2000.json` je 179 hodnot převedených z procent na podíly zaokrouhlené na čtyři desetinná místa. Palestina a Jižní Súdán používají ve hře kódy PSX a SDS místo PSE a SSD. Údaj za Jižní Súdán se vztahuje k území. U zbývajících 21 zemí odhadujeme podíl z dosaženého vzdělání.

Samostatná výdělečná činnost může být zcela formální. Pro odhad neformální práce proto kombinujeme tuto výchozí hodnotu s dostupností vzdělání, vymahatelností smluv a místní šedou ekonomikou. Podzaměstnanost odhadujeme podle rozdílu mezi dostupnými a využitými hodinami v průmyslu a službách. Model toleruje 14 % provozní rezervy a do dalšího výpadku započítá zhruba 38 % jako nedobrovolnou ztrátu hodin. Obojí jsou odhady. Neznáme skutečné preference pracovníků ohledně délky úvazku.

Obě skupiny se mohou překrývat. Zahrnují pouze zaměstnané. Nejistá práce snižuje příjmovou mobilitu a podíl příjmů, který získají chudší domácnosti. To mění jejich rezervy, zatížení nutnými výdaji a příští poptávku. Účet domácností přitom zachová celkový příjem.

## Kdo získá příjmy z domácí výroby

HDP zachycuje výrobu na území státu. Hrubý národní důchod přičítá čisté prvotní příjmy ze zahraničí, včetně dividend, úroků a mezd přeshraničních pracovníků. Remitence jsou transfery. Zvyšují příjem přijímající domácnosti, do národního důchodu se nezapočtou.

Kontrolní srovnání [HND](https://api.worldbank.org/v2/country/all/indicator/NY.GNP.MKTP.CD?date=2000&format=json&per_page=300) a [HDP](https://api.worldbank.org/v2/country/all/indicator/NY.GDP.MKTP.CD?date=2000&format=json&per_page=300) ze Světové banky za rok 2000 ukazuje u Irska rozdíl −12,8 %, Lucemburska −11,5 %, Malajsie −8,1 % a Česka −1,9 %. Jde o orientační srovnání celoročních veličin. Z těchto rozdílů nelze přímo vyčíst podíly vlastníků ani výši dividend.

Katalog proto obsahuje odhady zahajovacího podílu zahraničního kapitálu a rozdělení mezi hlavní země vlastníků pro 12 ekonomik. V Irsku je to 48 % podnikové produkce, v Česku 8,5 %. Výchozí podíly klesají o 0,4 % měsíčně. Ve všech zemích přibývají podíly podle skutečného stavu investic z minulé uzávěrky. Kapitál odhadujeme na 2,5 ročního HDP a součet podílů omezujeme na 60 %. Přidaná hodnota zahraničních podniků zůstává součástí domácího HDP. Mzdy místních zaměstnanců také zůstávají doma.

Výplata vlastníkům vychází z rozdělitelných dividend po zdanění a zadržení zisků. Probíhá po úhradě nákupů a přeshraničních mezd a remitencí. Převod je omezen disponibilním příjmem a zůstatkem likvidních úspor. Neuhrazený podíl zůstává doma. Příjemce získává totožnou částku v USD do příjmů i konečného zůstatku domácností. Příchozí dividendy nemohou financovat další odchozí dividendy v témže měsíci. Jde o zjednodušení bez samostatných rozvah nadnárodních podniků.

## Námořní služby

Záznam uskutečněné plavby přiřadí odběrateli služby výchozího zahraničního přístavu a poplatky za skutečně využitý Suezský nebo Panamský průplav. Částky se dělí podle využité kapacity v existující námořní evidenci. Vlastní domácí služby nevytvářejí zahraniční platbu. Průjezd Malackým průlivem sám o sobě nepřináší Singapuru mýto. Zadržené zásilky nevynášejí nic. Změna trasy převádí výnos pouze na skutečně využité průplavy.

Hodnota nákladu měří obsloužený obchod. Jako vývoz a souvztažný dovoz služeb účtujeme pouze tržby z poplatků. Přidanou hodnotu odhadujeme na 65 % tržeb, maximálně 40 % aktuální přidané hodnoty služeb. Tato část se vyčlení uvnitř dosavadního výkonu služeb pro dopravu a promítne se do její poptávky, zaměstnanosti a investic. Hodnota zboží ani tržby se podruhé nepřičítají k HDP. Samostatnou překládku v mezilehlém přístavu bez záznamu skutečného odbavení model neodhaduje.

Automatické testy `LivelihoodTests` kontrolují součet dividend, návaznost na účty domácností a HND, omezení počtem zaměstnaných a odklon lodí. `MarketTests` kontrolují soulad výdajů, produkce, odvětví, úspor jednotlivých kvintilů a světového zahraničního obchodu.
