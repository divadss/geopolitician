# Bhútán a vnitrozemské ekonomiky ve World 2000

## Pokrytí a prameny

[Katalog](../../data/catalogs/development-2000.json) obsahuje ARM, BDI, BFA, BOL, BTN, GEO, KGZ, LAO, LSO, MLI, MNG, MWI, NER, NPL, PRY, RWA, SWZ, TJK, UGA a ZMB. Gruzie slouží i ke srovnání s přímořskou ekonomikou. Volba země v katalogu neznamená automaticky vnitrozemskou trasu. Tu určuje samostatný seznam koridorů.

- Z [World Development Indicators](https://databank.worldbank.org/source/world-development-indicators) pochází výchozí roční objem čisté pomoci [DT.ODA.ODAT.CD](https://data.worldbank.org/indicator/DT.ODA.ODAT.CD?locations=BT) v milionech běžných USD za rok 2000. Pozdější platby vznikají podle prostředků dárců a průběhu dohod. Délka života vychází z [SP.DYN.LE00.IN](https://data.worldbank.org/indicator/SP.DYN.LE00.IN?locations=BT) za rok 2000. Roční změna je rozdíl let 2004 a 2000 dělený čtyřmi. Stejný postup u [EG.ELC.ACCS.ZS](https://data.worldbank.org/indicator/EG.ELC.ACCS.ZS?locations=BT) dává tempo nových přípojek v podílech obyvatelstva. Záporné změny ve výběrových šetřeních neznamenají demontáž sítě.
- [Kalkata](https://smportkolkata.shipping.gov.in/) je novým uzlem v Západním Bengálsku. Souřadnice jsou přibližné a kapacita vychází ze stejného regionálního pravidla jako u ostatních přístavů. Náhradní spojení Bhútánu a Nepálu přes Bangladéš vyžaduje průchod Indií. Na vícestátních trasách rozhoduje nejméně otevřený přechod a dostupná kapacita terminálu. Obtížný terén snižuje dosah sítě tam, kde chybí pozorovaná délka komunikací, a zdražuje nákladní dopravu.
- Ke kontrole výroby, spotřeby a obchodu slouží [OWID Energy](https://github.com/owid/energy-data/blob/master/owid-energy-data.csv). Průmyslová zátěž Bhútánu roste podle skutečného uvádění bloků [Kurichhu](https://www.drukgreen.bt/projects/kurichhu-hydropower-plant/) do provozu.
- Podkladem pro institucionální přechod je [ústava Bhútánu z roku 2008](https://www.constituteproject.org/constitution/Bhutan_2008), zejména články 2 a 12, a [první parlamentní volby](https://archive.ipu.org/parline-e/reports/arc/2035_08.htm). Počáteční rozdělení 105 místních, 35 vládních a 10 mnišských mandátů zůstává až do prvních voleb.

## Modelová rozhodnutí

Partner, podíl dovozu, hlavní poskytovatel a úvěrový rámec v katalogu jsou odhady. Jeden poskytovatel zastupuje více dárců. Model není rekonstrukcí bilaterálních účtů. Po odečtení [smluvních závazků](public-finance.md#smluvní-podpora-rozpočtů), ostatních grantů a čistého čerpání pomoci připadá 80 % zbývajícího objemu na granty a 20 % na zvýhodněné úvěry. Z grantů připadá 15 % na zdravotnictví. Samostatný projektový úvěr na infrastrukturu dosahuje v Bhútánu nejvýše 16 % měsíčního HDP. Celá nová podpora podléhá limitu dárce, stavu vztahů a schopnosti splácet. Po pěti letech zdroje postupně klesají do konce desátého roku. Úrok je 1,5 % ročně, splátky jistiny začínají po 90 měsících. Při pozastavení zůstává jistina v účtech.

Účet příjemce a protistrany rozlišuje převod, úrok a změnu jistiny. Uhrazené prostředky na infrastrukturu vstupují do příštího investičního rozpočtu podle podílu regionu na produkci. Dodávky investičních statků omezují skutečné investice. Tytéž granty již nefinancují opravy ani obecné zvýšení produktivity. Dovoz strojů v době výstavby vodních elektráren nabíhá postupně. Úvěrovou likviditu může banka doplnit prodejem až 1,2 % ostatních aktiv měsíčně s jednoprocentním diskontem. Požadavky na kapitál dál platí.

V Bhútánu, Nepálu a Laosu má měsíční monzunový profil průměr jedna. Paměť počasí přenáší pouze odchylku od sezóny. Z přírůstku elektrifikace se uplatní až 83 % ročního tempa podle investic, kvality dodávek a zbývajícího prostoru. Hodnota dodané vodní energie se přesouvá z tržních služeb do energetiky při modelových 29 USD/MWh s omezením dostupnou přidanou hodnotou. Vývozní faktura vstupuje do zahraniční bilance pouze jednou.

U smluv Bhútán–Indie a Laos–Thajsko jsou délka 20 let, cenová váha a roční odběry 1,45 a 2 TWh modelové. Přednostní nákup omezuje poptávka, přebytek výrobce, obchodní pravidla i přenosová kapacita. Neodebranou elektřinu odběratel neplatí. Roční průmyslová zátěž při plném náběhu přidává 0,24 a 0,03 TWh.

Zdravotní dostupnost ovlivňuje terén, urbanizace, vyloučení ze služeb a zdravotní granty. Epidemie, poškození a nedostatek potravin dál mění délku života. Po čtyřech letech se historický trend dále neprodlužuje.

Panovník může od září 2001 iniciovat přípravu ústavy. Krize nebo nedostatečná stabilita, loajalita či legitimita proces pozastaví. Po 42 aktivních měsících se otevírají konzultace, po 66 registrace stran a po 78 může být přijata ústava. Při splnění podmínek může král předat trůn dědici už za života. Sněmovna má po volbách 47 členů, vládu sestavuje volební model a hlava státu zůstává oddělená od premiéra. Délky fází, politické prahy a podíly vlivu jsou modelové. Výsledek voleb není předepsán.

## Porovnání s původním během

Scénář `00-world.json`, denní krok se zapnutými událostmi a seed 2000. Původní běh používá revizi `b210846`. Růst vychází z celoročního reálného HDP v roce 2004 proti roku 2000. Populace je červnová, délka života je průměr dvanácti měsíců. Přípojky a rezervy odpovídají konci roku. Kalibrace pracuje s údaji ze stejného období, takže tato kontrola neměří předpovědní schopnost pro další roky.

| Bhútán v roce 2004 | Před změnou | Po změně | Historická hodnota |
|---|---:|---:|---:|
| Růst reálného HDP | −8,77 % | 32,11 % | 34,36 % |
| Dovoz v milionech USD | 196,0 | 430,3 | 436,9 |
| Vývoz v milionech USD | 153,5 | 198,3 | 218,0 |
| Rezervy bez zlata v milionech USD | 129,6 | 267,4 | 398,6 |
| Počet obyvatel | 658 046 | 658 048 | 650 544 |
| Délka života v letech | 59,08 | 64,93 | 65,29 |
| Přístup k elektřině | 40,2 % | 52,1 % | 51,9 % |
| Výroba v TWh | 2,373 | 2,351 | 2,33 |
| Poptávka v TWh | 0,364 | 0,756 | 0,73 |
| Čistý vývoz elektřiny v TWh | 1,968 | 1,509 | 1,60 |

Prosincový podíl nesplácených úvěrů klesl z 18,2 na 7,7 %. Nové prosincové úvěry dosáhly 70,9 milionu ngultrum oproti původní nule. Model nadále podhodnocuje rezervy a nezaměstnanost. U kontrolních zemí se odchylka růstu zmenšila například v Tádžikistánu. V Kyrgyzstánu a Nepálu se zvětšila. Je potřeba ověřit, jak velkou část financování v těchto ekonomikách skutečně využily podniky a kolik připadlo na jiné účely.

V delší kontrole do června 2009 převzal dědic trůn v prosinci 2006. Po reformě následovaly volby 1. května 2008. V tomto běhu získala PDP 36 a DPT 11 křesel. Historicky se hlasovalo v březnu a vyhrála DPT. Hra rozlišila předsedu vlády a panovníka i po sestavení kabinetu. Test `RoyalCharterPausesInACrisisAndLeadsToAnElectedCabinet` kontroluje také pozastavení reformy a obnovení volebního kalendáře.
