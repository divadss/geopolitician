# Vyznání, společnost a stát

## Co hráč vidí

V mapových vrstvách je předvolba **Náboženství**. Zobrazuje nejpočetnější skupinu nebo podíl vybraného vyznání. Přepnutí úrovně mapy rozliší státy a regiony. Barva společná více menším tradicím je jen zkratka v legendě. Přesný název a podíl jsou v popisku. V části **Území a obyvatelstvo** jsou podíly obyvatel, náboženská praxe a příčiny napětí. U státu je po první roční uzávěrce dostupný graf a tabulka ročních hodnot.

V zakládací listině lze zvolit světský stát nebo státní náboženství a konkrétní směr. Bez výslovného určení se při přijetí použije nejpočetnější náboženská obec. Teokracie vyžaduje státní náboženství. Program v Kanceláři vlády umožňuje přijmout nebo zrušit státní vyznání, upravit ochranu menšin a svobodu vyznání, měnit výuku a financování. Zákonné nastavení a jeho skutečný účinek se zobrazují zvlášť.

Koordinátor zpracuje vládní rozhodnutí v existující frontě. Po přijetí příkazu ověří úřad, mandát, pravomoci a podle ústavy hlasování, přezkum a ratifikaci. Ústavní volba stojí sedm bodů politického kapitálu, ostatní opatření dvě. Shodné a zamítnuté návrhy žádný kapitál nestojí. Zákon platí do další změny. Vláda může vyčlenit nejvýše dvě procenta již uhrazené veřejné spotřeby na služby komunit. Při rozpočtové uzávěře se granty nevyplácejí.

## Složení obyvatel

- Výchozí národní skladba používá osm původních agregátů světa roku 2000. Skript rozepisuje křesťanství, islám a místní tradice z 27 uložených kategorií včetně obyvatel bez vyznání a nevyplněných odpovědí. Podíly v součtu dávají jednotku. Při souběžných příslušnostech platí normalizace původního katalogu. Záznam bez vyplněného vyznání se nezaměňuje s odpovědí bez vyznání.
- Zdrojem je Maoz a Henderson, [World Religion Project, verze 1.1](https://correlatesofwar.org/data-sets/world-religion-data/), národní soubor. Původ sedmi doplnění eviduje [datová dokumentace](DATA.md#religion-membership-and-flags). Pro Vatikán a Východní Timor je křesťanský podíl přiřazen ke katolické tradici. Kde směr nelze určit, zůstává v ostatních směrech své rodiny.
- Regionální rozložení je modelový odhad. Katalog `faith-regions.json` obsahuje relativní váhy pro vybrané oblasti se známou koncentrací, úvodní ústavní uspořádání a omezený seznam poutních míst. Váhy nepředstavují statistiku ze sčítání. Jinde se použije slabá korekce podle urbanizace či hustoty osídlení. Iterativní vyrovnání řádků a sloupců zachová počty obyvatel regionů i národní součty. Například důležitá jsou odlišná rozložení pro Paňdžáb a Kašmír, Bali, jih Iráku, sever Nigérie a jednotlivé české kraje.
- Náboženská praxe je index 0 až 100. Úvodní hodnoty odvozuje model z dostupných společenských postojů, podílu nepřihlášených, urbanizace a minulého vývoje. Sčítání příslušnosti samo o sobě neměří aktivitu ani politické preference.
- Při měsíční uzávěrce se hromadně přenesou podíly podle realizovaných toků včetně vnitrostátního pohybu, azylu a návratů. Přesuny ve stejném měsíci čerpají ze stejné výchozí skladby. Narození a úmrtí bez další informace zachovávají místní proporce. Stávající evidence obyvatel zůstává jediným zdrojem početních změn.
- Jednou ročně se aktualizuje praxe a mění příslušnost mezi přihlášenými a lidmi bez vyznání. Působí generační obměna, školy, prostředí, předchozí trend, svoboda projevu a kolísání podle semene. V obou směrech se mění nejvýše 0,9 % výchozí skupiny za rok. Trend z let 1990 až 2000 slábne ročně o desetinu. Uložená řada drží počáteční stav a až sto posledních ročních uzávěrek.
- Změna území přenáší region i s jeho obyvateli. Uprostřed měsíce se přepočítá složení státu, zatímco místní výsledky služeb a vyloučení se aktualizují při další měsíční uzávěrce. Nový stát dostane vlastní výchozí řadu. Při federaci se pro mapu a federální profil váží obyvatelstvo členských zemí, které si zachovávají domácí pravidla. U starších uložených her se počáteční rozklad doplní při obnově, chybějící historie se nedopočítává.

## Reakce společnosti a diplomacie

Skutečná svoboda vyznání kombinuje zákon, občanské svobody a ochranu menšin. Nerovné zacházení se měří zvlášť pro jednotlivé skupiny při výpočtu místního vyloučení. Obecné uznání islámu či křesťanství zahrnuje všechny jejich směry. Tolerance a vztahy s náboženskými institucemi se přizpůsobují postupně. Nesoulad mezi školní politikou a praxí, vyloučení a odpor po změně vyvolávají napětí. Jeho následky zahrnují ztrátu podpory, protesty a žádosti o azyl. Odchody sdílejí běžné limity hranic, tras a bydlení. Práce komunit pomáhá zejména tam, kde chybí zdravotní služby.

Při kontrole pozemních hranic se hledá místní skupina tvořící nejméně jedno procento obyvatel regionu, která je doma v menšině a tvoří alespoň patnáct procent populace na druhé straně. K diplomatickému tlaku je nutné vyloučení, omezená svoboda a další místní nespokojenost. Samotné vyznání nezakládá spor. U jedné dvojice rozhoduje nejsilnější místní tlak. Samostatnou příčinou incidentu může být omezení přístupu k významnému místu na sporném území. Pomoc vybírá prostředky z rozpočtu dárce a projeví se v regionu. Pokud již probíhá vyjednávání nebo delší klid zbraní, důvěryhodné komunitní organizace mohou snížit rozdíl požadavků při jednání. Nemohou přepsat podmínky kapitulace ani příkazy k ukončení války.

## Ověření

Podrobné příkazy a výsledky jsou v [kalibrační zprávě](calibration/faith.md). Při běžné simulaci nejsou k dispozici kontrolní řady z let 2005 a 2010. Kontrola se týká podílů, zachování obyvatel, změn v čase, aktualizace hranic a rozhodování. Hodnoty praxe, tolerance, napětí a práv jsou modelové indexy, pro něž nemáme srovnatelnou roční řadu pro celý svět.
