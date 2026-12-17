# Švýcarsko ve World 2000

## Vstupy a omezení

Vstupní populace, nominální produkt, zaměstnanost, objem průmyslu a potravinová bilance zůstávají národními kontrolními součty. Katalog `swiss-2000.json` obsahuje 26 kantonů. Příjem na obyvatele, účast na trhu práce, nezaměstnanost, průmyslová intenzita, výzkum a produkce potravin na obyvatele jsou relativní modelové váhy. Jde o odhady podle hospodářské specializace, hustoty osídlení a terénu. Přesná časová řada kantonálního HDP za rok 2000 není podkladem těchto vah. Část potravin vzniká průběžně, zbytek má dvě sezónní sklizně. Jídlo zůstává jedinou komoditou.

Základ pro srovnání poskytují [World Development Indicators](https://databank.worldbank.org/source/world-development-indicators) a [Our World in Data Energy](https://github.com/owid/energy-data). Roční růst v tabulce je kumulativní změna součtu reálného produktu vůči roku 2000. Populace je v červnu v milionech, nezaměstnanost a kurz jsou průměry měsíčních hodnot. Obchod a rezervy bez zlata jsou v miliardách běžných dolarů. Výroba a čistý dovoz elektřiny jsou v TWh. Záporný dovoz znamená přebytek. Poměr sklizně a poptávky je herní ukazatel, metodicky se liší od kalorické soběstačnosti.

## Ekonomika a infrastruktura

- Švýcarská národní banka řídí frank i při užívání v Lichtenštejnsku. Zůstává jediná úroková sazba a tržní kurz. Příliv kapitálu při mezinárodním stresu závisí na důvěryhodnosti a otevřenosti. Intervence se účtují proti zásobě rezerv. Měnové unie si zachovávají společný cíl.
- Obchod reaguje na reálný kurz s měsíční vahou nové informace 20 %. Citlivost je průměrem kantonálních specializací váženým produkcí. Cenový dopad na marže je aproximace. Správa aktiv se účtuje v rámci skutečně uskutečněných služeb, klientská jistina se do produktu nepřičítá. Finanční centra mají větší podíl zahraničních expozic a zesílený přenos ztrát do úvěrů a výběrů vkladů.
- Místní daně ovlivňuje kanton a dluhová služba. Kantonální účet rozděluje stávající veřejné výdaje a vyrovnávací transfery. Federální rozpočtová brzda od roku 2003 reaguje na deficit očištěný o fázi cyklu. Zjednodušená pravidla nepředstavují přesnou reprodukci daňových sazeb nebo pozdější reformy vyrovnání.
- Přeshraniční zaměstnanost reaguje na mzdu v cíli, dostupnost silnic a železnic, dohody od června 2002 a další etapy v letech 2004 a 2007. Přechod hranice kvůli práci nemění počet obyvatel. V počátečním cyklu je odečten překryv příspěvku vývozu služeb a pracovní kapacity. Nábor omezuje dostupnost kvalifikace a bydlení.
- Odhad kapacity sezónní akumulace činí 8,8 TWh ve Švýcarsku a 3,2 TWh v Rakousku. Voda se převádí mezi měsíci odděleně od přečerpávání. Obousměrné špičkové a mimošpičkové dodávky procházejí stávajícím obchodním a síťovým účtováním. Jejich velikost je modelová. Výpadek gotthardského koridoru zdražuje přepravu a přesouvá část výkonu do Valais.
- Vstupní počty záloh a maximální měsíční povolání jsou modelové parametry milice. Skutečné povolání nadále omezuje rozpočet, pracovní síla, oprávnění a volné zálohy.

## Politické instituce

Podklady pro pravidla poskytují [švýcarská spolková ústava](https://www.fedlex.admin.ch/eli/cc/1999/404/en), zejména články 138 až 142, 149, 175 a 176, [Spolková kancelář](https://www.bk.admin.ch/ch/d/nrw/index.html) a [švýcarský politický systém](https://www.ch.ch/en/political-system/).

Složení sedmičlenné rady začíná poměrem 2 + 2 + 2 + 1. Po volbách se opírá o sílu parlamentních stran. Předsednictví se střídá po roce. Funkce má ve hře jen stranickou příslušnost. Dvě stě mandátů Národní rady se dělí mezi kantony s minimem jednoho mandátu. Preferenční hlasy upravují váhu jednotlivých listin. V jednomandátových obvodech rozhoduje nejsilnější listina.

Iniciativa vyžaduje 100 000 podpisů za 18 měsíců, fakultativní referendum 50 000 za 100 dní. Model vyhodnotí uplynulou lhůtu v měsíční uzávěrce. U ústavních změn se vyžaduje většina hlasujících a kantonů. Šest kantonů má poloviční hlas. Domácí souhlas s přijetím závazku kolektivní obrany může vzniknout při napadení a po něm. Švýcarsko využívá dvojí většinu, Rakousko kvalifikovanou parlamentní většinu a Irsko lidové hlasování. Jde o zjednodušené politické podmínky hry.

## Ověření

Soubor [svycarsko-2004.csv](svycarsko-2004.csv) porovnává výchozí revizi 5383674 se změněnou simulací. Obě běží s denním krokem a zapnutými událostmi. Základní seed je 2000, alternativní 2027. V samostatných bězích se v lednu 2001 snížil výkon vodních elektráren o 20 % na dvanáct měsíců nebo jednorázově posílil frank o 15 % vůči dolaru. Po zásahu se kurz vyvíjí volně. Historické odchylky vyjadřují rozdíl proti konkrétní trajektorii, nikoli odhad pravděpodobnosti.

### Výsledky

| Ukazatel v roce 2004 | Původní běh | Nový běh | Druhý seed | Historie |
|---|---:|---:|---:|---:|
| Reálný produkt proti roku 2000 (%) | 7,67 | 3,46 | 4,40 | 4,32 |
| Nezaměstnanost (%) | 1,86 | 3,94 | 3,87 | 4,32 |
| Obyvatelstvo (mil.) | 7,409 | 7,409 | 7,409 | 7,390 |
| CHF za USD | 1,604 | 1,496 | 1,491 | 1,243 |
| Inflace (%) | 0,22 | −0,34 | −0,29 | 0,80 |
| Vývoz (mld. USD) | 161,71 | 161,13 | 163,27 | 207,97 |
| Dovoz (mld. USD) | 145,83 | 143,23 | 144,42 | 180,73 |
| Elektřina (TWh) | 63,48 | 63,90 | 67,74 | 63,87 |
| Sklizeň vůči poptávce (%) | 95,27 | 65,97 | 59,43 | — |

Při výpadku vodních zdrojů v roce 2001 klesl čistý vývoz elektřiny z 9,24 na 3,16 TWh. Nepokrytá poptávka činila 0,20 %. Posílení franku zvýšilo počet dojíždějících ze zahraničí ze 149 na 175 tisíc. Růst vývozu v dolarech byl menší než posílení měny. Ve všech čtyřech bězích se přidělilo 200 mandátů ve 26 kantonech a řádný termín následujících voleb vyšel na 21. října 2007.

Ke kontrole zůstává zejména rozdíl mezi historickou a simulovanou inflací, velikost posílení franku, dolarová hodnota zahraničního obchodu a přeshraniční dodávky elektřiny. Vysoký růst Lichtenštejnska vyžaduje samostatnou kontrolu. Použité časové řady neposkytly srovnatelné reálné HDP této země.
