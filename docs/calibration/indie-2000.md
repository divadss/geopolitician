# Indie a srovnatelné ekonomiky ve World 2000

## Výchozí údaje

- [Economic Survey 2010–11, statistická příloha, tabulka 1.8](https://www.indiabudget.gov.in/budget2011-2012/es2010-11/estat1.pdf) obsahuje čistý produkt na obyvatele v běžných rupiích za rok 1999/2000. Údaje z 32 řádků určují relativní váhy pro 34 regionů. Ándhrapradéš a Telangána mají stejnou váhu na osobu, stejně tak Džammú a Kašmír a Ladak. Pro Lakadivy a sloučené území IN-DH jsou odhady 19 500 a 27 000 INR. Národní součty HDP, pracovní síly, počtu nezaměstnaných a průmyslové produkce zůstávají určující. Čistý produkt není stejný ukazatel jako hrubý produkt.
- [Census of India 2001](https://censusindia.gov.in/census.website/data/census-tables) slouží jako orientace pro zaokrouhlené podíly městského obyvatelstva a pracujících. Jde o aproximace v hranicích herní mapy. Podíly průmyslu, zavlažovaných ploch a rozdíly v nezaměstnanosti, mzdách a zdravotní péči jsou modelové odhady. Vstupy jsou v [katalogu regionů](../../data/catalogs/regions-2000.json).
- [World Development Indicators](https://databank.worldbank.org/source/world-development-indicators) poskytují délku života při narození (SP.DYN.LE00.IN), městský podíl (SP.URB.TOTL.IN.ZS), HDP (NY.GDP.MKTP.KD a NY.GDP.MKTP.CD), obchod (NE.IMP.GNFS.CD a NE.EXP.GNFS.CD), rezervy bez zlata (FI.RES.XGLD.CD), nezaměstnanost (SL.UEM.TOTL.ZS), populaci (SP.POP.TOTL) a přístup k elektřině (EG.ELC.ACCS.ZS). Výrobu elektřiny a vodní zdroje porovnáváme s [OWID Energy](https://github.com/owid/energy-data). Výroba je hrubá, poptávka ve hře je po odečtení síťových ztrát.
- [Parametry pro 12 ekonomik](../../data/catalogs/emerging-2000.json) obsahují výchozí délku života a roční změnu odvozenou z let 2000–2004. U Nepálu má přednost starší vývojový profil. Ostatní koeficienty jsou kalibrační odhady. Kontrola na stejném období měří shodu s historickými daty, nikoli přesnost předpovědi.

## Pravidla simulace

1. Historický růst poptávky se snižuje o překryv s růstem produktivity a investic. Vzniklý rozdíl znovu nezvyšuje výnos z dohánění. Po úvodních pěti letech má růst pracovní síly jediný příspěvek.
2. Kapacita dodávat digitální služby závisí na vzdělání, elektřině, financování a cyklu. Vývoz se vykazuje až při vypořádání u partnera. Samostatně se vyvíjí zbývající obchod a dovoz investičních vstupů. Kapitálový příliv zohledňuje přístup k financím, důvěryhodnost a riziko. Centrální banka hromadí rezervy nákupem přebytku a při prodeji nemůže vyčerpat víc, než má.
3. Přesun pracovníků mezi odvětvími zachovává počet pracovních míst při dané zaměstnanosti. Formalizace závisí na vzniku firem, správě, vstupních bariérách a riziku. Mění počet pracovníků v neformální ekonomice a výběr daní.
4. Dvě sezony a průběžná část dělí jedinou roční úrodu. Výchozí zásoba překlene první deficit a obsahuje rezervu v měsících spotřeby. Domácí spotřeba a vnitrostátní pomoc čerpají zásoby před doplněním a prodejem. Přepravu omezuje kapacita spojení. Monzun sdílí mezi regiony roční odchylku srážek a průtoku. Čerpání závisí na zásobě podzemní vody a elektřině, nezajištěné závlahy snižují sklizeň.
5. U sledovaných ekonomik se z tržních služeb přesouvá do energetiky nejvýše 17 USD přidané hodnoty za MWh využité výroby. Nevyužitá výroba je odečtena. Stejná oprava platí ve stálých cenách. Regionální přenosová kapacita závisí na zatížení, urbanizaci a technologiích, rozšíření na financované výstavbě.
6. Vnitřní stěhování reaguje na pracovní příležitosti a přetížení měst. Neformální bydlení je podíl místní populace. Vstupuje do dostupnosti služeb, zdravotnictví a produktivity. Přerozdělování části uskutečněných výdajů zohledňuje obyvatele, dostupnost péče a zaměstnanost. Čisté transfery dávají v národní měně nulu a promítají se do hodnocení vládních stran.
7. Váhy politické podpory vycházejí z oblastí působnosti stran v katalogu shromáždění. Jsou to odhady, nikoli výsledky jednotlivých okrsků. Levicová fronta a od roku 2004 partneři Kongresu mohou nominovat společného kandidáta podle důvěry a programové shody. Každý obvod vybírá zvlášť, strany si ponechávají vlastní podporu. NDA zůstává jedinou sdruženou kandidátkou podle výchozího katalogu.

## Ověření od ledna 2000 do prosince 2004

Scénář `data/scenarios/00-world.json`, `EventSeed = 2000`, denní krok `Advance(world, true)`, 60 měsíčních uzávěrek. Výchozí běh i výsledný běh zahrnují předchozí úpravy Bhútánu. Růst je změna ročního součtu reálného produktu roku 2004 vůči roku 2000. Městský podíl, nezaměstnanost a délka života jsou průměry za rok 2004. Populace je z června, devizové rezervy z prosince. Výroba a zahraniční obchod jsou roční součty.

| Indie | Před úpravou | Po úpravě | Reference |
| --- | ---: | ---: | ---: |
| Růst reálného HDP | 39,56 % | 27,70 % | 26,66 % |
| Růst populace | 7,40 % | 7,40 % | 7,38 % |
| Nezaměstnanost | 7,61 % | 7,84 % | 7,60 % |
| Městské obyvatelstvo | 30,92 % | 28,84 % | 28,77 % |
| Délka života v letech | 57,66 | 64,21 | 64,48 |
| Nominální HDP v mld. USD | 716,77 | 639,68 | 709,15 |
| Dovoz v mld. USD | 101,79 | 141,57 | 139,31 |
| Vývoz v mld. USD | 84,26 | 129,37 | 126,65 |
| Devizové rezervy v mld. USD | 33,79 | 130,66 | 126,59 |
| Výroba elektřiny v TWh | 634,60 | 697,46 | 698,32 |
| Z toho vodní elektrárny v TWh | 67,77 | 74,61 | 100,64 |

Podíl zemědělství na zaměstnanosti se od první do poslední uzávěrky snížil z 59,61 % na 55,82 %. Největší měsíční podíl nepokryté spotřeby jídla v roce 2004 klesl z 11,89 % na 1,20 %. Variační koeficient měsíčního reálného produktu klesl z 21,03 % na 11,73 %. Ve volbách 2004 získala CPI(M) v simulaci 29,58 % v Západním Bengálsku, 26,05 % v Kérale a 1,93 % v Uttarpradéši. Původní běh v těchto třech regionech dával 8,12–8,15 %. Rozděleno bylo 543 křesel.

Kontrolní skupinu tvoří Indie, Pákistán, Bangladéš, Nepál, Indonésie, Vietnam, Filipíny, Čína, Nigérie, Jižní Afrika, Brazílie a Mexiko. Průměrná absolutní chyba růstu reálného HDP klesla z 8,24 na 1,85 procentního bodu, u městského podílu z 1,83 na 0,33 bodu. Všech 720 uzávěrek splnilo návaznost devizových rezerv na intervence, na konci souhlasí regionální účty výroby a výdajů.

Největší odchylky Indie zůstávají u nominálního HDP, podílu vodních elektráren a jednotlivých měsíců s výpadky elektřiny. Nezaměstnanost je proti původnímu běhu méně přesná. Mimo Indii je stále výrazně podhodnocená výroba elektřiny v Číně (1 475 proti 2 203 TWh), v Bangladéši a Nepálu zůstává sezónní nedostatek potravin. Kalibrace pracuje s jediným seedem, časový průběh a reakce na mimořádné události vyžadují další nezávislé srovnání.
