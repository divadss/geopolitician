# Potravinová energie a výchozí poptávka ve World 2000

Ve [světové dávce](../../data/research/inbox/m5-food-balances/world-food-energy-supply-2000/packet.json) je roční potřeba 173 zemí. Přibyly [Svazová republika Jugoslávie](../../data/research/inbox/m5-food-balances/yugoslavia-kosovo-food-supply-and-harvest-2000/packet.json), [Palestina](../../data/research/inbox/m5-food-balances/palestine-food-supply-and-small-territories-review-2000/packet.json) a [devět zemí z ročenky OSN](../../data/research/inbox/m5-food-balances/un-statistical-yearbook-food-supply-2000/packet.json). Se samostatnými bilancemi Česka, Slovenska a KLDR má historický podklad pro výchozí poptávku 187 ze 198 zemí. Stejně jako v [českém a slovenském pilotu](../../data/research/inbox/m5-food-balances/czsk-one-unit-food-balance-and-prague-market-pilot-2000/packet.json) odpovídá jedna jednotka jídla 3,5 miliardy kcal. V této jednotce se vedou sklizně, zásoby, spotřeba, přeprava, obchody i pomoc.

## Historické údaje a převod

Pro 164 zemí používáme [historické bilance FAOSTAT](https://data.fao.org/catalog/dataset/87b832c1-418f-4ff2-8b44-4ce4650ffbcb) za rok 2000. Denní dostupnost potravinové energie na osobu udává součet Grand Total (položka 2901, ukazatel 664). Počet obyvatel v tisících pochází ze stejné bilance (položka 2501, ukazatel 511). Množství dostupné lidem slouží jako odhad poptávky. Část mohou domácnosti nespotřebovat. Krmiva, osivo, ztráty před prodejem i další užití už FAO odděluje při tvorbě bilance. Žádné dílčí komodity, zpracování ani dovoz k součtu nepřičítáme.

Převod násobí denní kcal na osobu počtem obyvatel a 366 dny přestupného roku. Součet v kcal dělíme 3 500 000 000 a národní výsledek zaokrouhlujeme na tři desetinná místa. Například v Německu vychází z 3 335,58 kcal na osobu a 83 512 000 obyvatel 29 129,517 jednotky jídla ročně.

Pokrytí poptávky ve hře popisuje dosažení takto odhadované výchozí úrovně. I při stoprocentním pokrytí mohli lidé v oblastech s nízkou historickou dostupností trpět nedostatkem výživy.

Ze 170 územních řad FAO skládáme národní součty podle území ve hře. Čína zahrnuje pevninu, Hongkong a Macao. Tchaj-wan má samostatnou bilanci. Souhrnnou řadu Číny č. 351 vynecháváme. Francii připočítáváme Francouzskou Polynésii a Novou Kaledonii, Spojenému království Bermudy a Nizozemsku tehdejší Nizozemské Antily. Tehdejší Súdán zahrnuje i jih země. Společný údaj pro Srbsko a Černou Horu neposkytuje přímé rozdělení mezi Srbsko a Kosovo na mapě hry.

Dalších devět zemí v roční řadě chybí. První dávka proto použila tříleté průměry denní dostupnosti a [počet obyvatel v roce 2000 podle WDI](https://databank.worldbank.org/metadataglossary/world-development-indicators/series/SP.POP.TOTL). Tento přepočet zůstává ve hře pro Somálsko.

- Pro Burundi, Demokratickou republiku Kongo, Eritreu, Libyi, Papuu Novou Guineu a Sýrii uvádí [FAO v tabulce 2 zprávy o potravinové nejistotě](https://www.fao.org/4/j0083e/j0083e07.htm) průměr 1999–2001. Pro Somálsko přebírá v poznámce se třemi hvězdičkami údaj za roky 1998–2000.
- Pro Komory a Seychely je zdrojem [tabulka 10.1 FAO, strany PDF 79 a 80](https://www.fao.org/4/y5085e/y5085e00.pdf#page=79), opět za roky 1999–2001.

## Roční údaje z archivní ročenky OSN

[Statistická ročenka OSN, 51. vydání, tabulka 12, strany 85–89](https://unstats.un.org/UNSDWebsite/Publications/StatisticalYearbook/syb51.pdf#page=95) přebírá odhady z databáze FAOSTAT Nutrition z července 2007. Ve [výtisku v digitální knihovně OSN](https://digitallibrary.un.org/record/636784/files/ST_ESA_STAT_SER_S_27_desa.pdf#page=95) jsme ověřili všech 17 řádků podle sloupců za roky 1999, 2000 a 2001. Obě kopie mají shodný zdroj. Používáme sloupec 2000. Metodika na straně 89 vyjadřuje průměrnou nabídku lidem včetně přítomných cizinců. Původní populační základ se mohl lišit od dnešního odhadu WDI.

| Země | kcal na osobu a den | Obyvatelé 2000 | Roční potřeba v jednotkách jídla |
|---|---:|---:|---:|
| Bahrajn | 2 796 | 637 582 | 186,417 |
| Bhútán | 2 674 | 596 863 | 166,897 |
| Cookovy ostrovy | 2 729 | 18 000 | 5,137 |
| Rovníková Guinea | 1 668 | 703 279 | 122,670 |
| Palau | 3 006 | 19 178 | 6,028 |
| Katar | 3 920 | 644 989 | 264,394 |
| Singapur | 3 569 | 4 027 887 | 1 503,270 |
| Tonga | 2 558 | 102 677 | 27,465 |
| Tuvalu | 2 734 | 9 544 | 2,729 |

U Cookových ostrovů chybí obyvatelstvo ve WDI. [Demografická ročenka OSN 2004, tabulka 5](https://unstats.un.org/unsd/demographic/products/dyb/DYB2004/Table05.pdf#page=5) uvádí přítomnou populaci k polovině roku zaokrouhlenou na tisíce. Pro dostupnost jídla používáme tento dobový odhad. [Pozdější řada WPP 2024](overeni-referenci-2000.md) uvádí 15 854 obyvatel, což by při stejné úrovni nabídky znamenalo 4,524 jednotky ročně. Počet obyvatel v samotném scénáři zůstává beze změny.

U Bhútánu uvádí [WFP v lednu 2001, odstavec 15 a poznámka 7](https://executiveboard.wfp.org/document_download/WFP-0000031265#page=8) z domácí výroby a dovozu 2 550 kcal na osobu a den podle výpočtů místní kanceláře a studie z roku 1998. Ročenka má výslovný údaj za rok 2000, který proto dostal přednost.

V dalších osmi zemích rok 2000 nahrazuje tříletý průměr 1999–2001. Počty obyvatel i přepočet jednotek zůstávají stejné. Staré údaje v první dávce zachováváme, obě verze se nesčítají.

| Země | kcal na osobu a den v roce 2000 | Původní roční potřeba | Nová roční potřeba |
|---|---:|---:|---:|
| Burundi | 1 715 | 1 089,322 | 1 160,365 |
| Demokratická republika Kongo | 1 590 | 8 292,168 | 8 397,800 |
| Komory | 1 886 | 98,103 | 105,727 |
| Eritrea | 1 535 | 392,409 | 360,687 |
| Libye | 3 220 | 1 841,782 | 1 786,307 |
| Papua Nová Guinea | 2 192 | 1 262,261 | 1 269,209 |
| Sýrie | 2 905 | 5 289,137 | 5 054,258 |
| Seychely | 2 311 | 20,616 | 19,606 |

### Dopad ročenky na běžnou simulaci

Oba kontrolní běhy měly stejný scénář. Lišily se pouze použitím uvedených 17 řad v katalogu jídla. V každém z 24 měsíců se shodoval světový součet všech odeslaných a přijatých množství včetně přesunů uvnitř zemí. Lednová kontrola rozlišuje výchozí rozdělení ročního množství mezi regiony a skutečný počet přítomných obyvatel před uzávěrkou. Proto se i roční součty v následující tabulce liší od počátečních hodnot.

| Země | Poptávka za první rok původně | Poptávka s ročenkou | Změna | Sklizeň původně | Sklizeň s ročenkou |
|---|---:|---:|---:|---:|---:|
| Rovníková Guinea | 217,33 | 126,36 | −41,86 % | 232,81 | 135,36 |
| Katar | 198,01 | 270,56 | +36,64 % | 187,12 | 255,67 |
| Singapur | 1 220,55 | 1 518,43 | +24,41 % | 1 106,17 | 1 376,13 |
| Tonga | 30,89 | 27,54 | −10,84 % | 31,70 | 28,27 |
| Sýrie | 5 349,59 | 5 112,02 | −4,44 % | 5 219,48 | 4 987,70 |
| Demokratická republika Kongo | 8 414,87 | 8 522,06 | +1,27 % | 7 176,19 | 7 267,61 |
| Všech 17 zemí | 20 572,81 | 20 699,44 | +0,62 % | 18 823,05 | 18 908,33 |

Ve druhém roce se u 17 zemí souhrnný zahraniční dovoz změnil z 2,964 na 3,047 jednotky, vývoz z 10,458 na 11,900 a konečná zásoba ze 17 828,16 na 18 001,83. V obou bězích model pokryl celou jejich poptávku. Tato zkouška ročenky předcházela samostatnému zapojení zahraničních dodávek do Singapuru. V původním běhu Singapur po celé dva roky nic nenakoupil v zahraničí, protože odhad sklizně i zásob se odvíjel od celé poptávky.

## Jugoslávie a Kosovo

[FAO v řadě 220001](https://data.fao.org/catalog/dataset/955d6564-40a9-48b4-b51b-f19d65bb3539) nabízí samostatné hodnoty pro Srbsko a Černou Horu od roku 2001. Pro rok 2000 přebíráme odhady 2 754 a 2 611 kcal na osobu a den. Po vynásobení počty obyvatel 7 516 346 a 604 950 z WDI a přepočtu na přestupný rok získáme pro vládu SRB celkem 2 329,803 jednotky. Obyvatelstvo Kosova do tohoto součtu nevstupuje.

[FAO v únoru 2001](https://www.fao.org/4/x9702e/x9702e07.htm) uvádí 5,2 milionu tun obilovin pro Svazovou republiku Jugoslávii. Použití pro SRB předpokládá stejné vymezení jako [samostatná mise FAO a WFP pro Srbsko a Černou Horu](https://www.fao.org/4/x7962e/x7962e00.htm). Pro KOS používáme [odhady obecních zemědělských úřadů po sklizni roku 2000](https://www.fao.org/4/y1578e/y1578e00.htm), tabulky 2 a 3. Součet 204 563 tun pšenice a 245 257 tun kukuřice je spodním odhadem produkce obilovin. Skutečné množství včetně ostatních plodin mohlo být vyšší.

Oba údaje doplňují chybějící podklady pro obvyklé pravidlo hry. Obiloviny v tunách na osobu dělíme 0,32 a výsledek omezíme na rozmezí 0 až 2. Každá jednotka odchylky od středu 1 změní odhad roční sklizně jídla o 1,5 měsíční potřeby od základu 12,35. Tento vztah je odhad. Samostatné druhy plodin se ve hře neskladují ani nepřepravují.

## Západní břeh a Gaza

Pro PSX používáme [profil FAO pro Palestinu](https://www.fao.org/4/aq043e/aq043e.pdf#page=17) s dostupností 2 186 kcal na osobu a den. Nejbližší srovnatelný údaj je průměr za období 2000–2002 se středem v roce 2001. [Tabulka zemí FAO](https://www.fao.org/4/ae881e/ae881e00.pdf#page=79) uvádí po zaokrouhlení 2 190. Přepočet s 2 922 153 obyvateli podle WDI za rok 2000 dává odhad 667,984 jednotky jídla. Vycházíme z dobového profilu s přesností na jednotlivé kcal. [Pozdější vydání z října 2010](https://www.fao.org/fileadmin/templates/ess/documents/food_security_statistics/country_profiles/eng/Palestina_E.pdf#page=1) uvádí 2 160 kcal na osobu a den, což by při stejné populaci odpovídalo 660,039 jednotky.

Západní břeh a Gaza sdílejí jediný součet, rozdělený podle herní populace. [Starší šetření domácností](https://www.fao.org/4/j1575e/j1575e04.pdf#page=7) popisuje odlišnou spotřebu v obou regionech v letech 1996–1998. Z tohoto šetření nelze vyčíst podíly na nabídce roku 2000.

## Kalorická soběstačnost

[Japonské ministerstvo zemědělství, tabulka ⑤, strana PDF 16](https://www.maff.go.jp/j/press/kanbo/anpo/attach/pdf/240808-4.pdf#page=16) uvádí podíl domácí produkce na celkové dodávané energii. U zpracovaných a živočišných výrobků zohledňuje dovážené suroviny a krmiva. Roční potřebu vynásobíme přímo tímto podílem, který u vývozců může převýšit 100 %. Výsledek odhaduje souhrnnou domácí produkci pro hru. Zahrnutí nápojů a závislých území se mezi výkazy liší. Podíl přenášíme rovnoměrně na regiony dané vlády.

| Země | Podíl v roce 2000 | Roční sklizeň v jednotkách jídla |
|---|---:|---:|
| Německo | 96 % | 27 964,336 |
| Španělsko | 96 % | 13 587,479 |
| Francie | 132 % | 29 637,048 |
| Nizozemsko | 70 % | 3 830,526 |
| Japonsko | 40 % | 15 245,066 |
| Spojené státy | 125 % | 139 681,931 |
| Jižní Korea | 51 % | 7 586,719 |
| Austrálie | 280 % | 16 864,268 |
| Kanada | 161 % | 18 117,921 |
| Spojené království | 74 % | 15 407,107 |
| Itálie | 73 % | 15 957,301 |
| Švédsko | 89 % | 2 558,759 |
| Švýcarsko | 59 % | 1 521,067 |

U těchto třinácti zemí zohledňuje historický poměr i průběh počasí. V prvním roce se proto při sklizni znovu nelosuje počasí. Další roky zůstávají proměnlivé. Obchodní toky určuje dostupná přeprava, nabídka a poptávka.

V kontrolním běhu 36 měsíčních uzávěrek se po jednotlivých letech shodoval světový součet zahraničního dovozu a vývozu. V Německu, Španělsku a Francii byla uspokojena veškerá poptávka po jídle. V Nizozemsku chybělo ve druhém roce 0,132 a ve třetím roce 1,663 jednotky jídla, v obou případech méně než 0,04 % roční poptávky. Údaj o soběstačnosti neurčuje skutečnou výši obchodních toků. Část deficitu v tomto běhu pokrývají dřívější zásoby.

[Zdrojová dávka](../../data/research/inbox/m5-food-balances/maff-food-self-sufficiency-2000/packet.json) obsahuje celkem 15 poměrů. U Norska a Tchaj-wanu se liší zacházení s dováženými krmivy. Norsko má odlišné zacházení také s vývozem. Pro Japonsko jde o fiskální rok počínající dubnem 2000. Při zkušebním nasazení všech 13 srovnatelných poměrů na původní síti zůstalo ve druhém roce bez dodávek 29,5 % potřeby Japonska, 15,1 % Jižní Koreje a 8,2 % Švýcarska. Australským výrobcům se hromadila zásoba na přibližně 43 měsíců. Tyto výsledky se vztahují k původní síti.

U nově připojených odběratelů ve Spojeném království, Itálii, Švédsku a Švýcarsku chybí měřené směry obchodu. Jejich modelovou měsíční průchodnost odhadujeme jako dvanáctinu roční dostupnosti vynásobenou dovozním podílem podle MAFF. Mezi možné dodavatele zařazujeme země ze stejného vzorku s doloženým přebytkem, tedy Austrálii, Francii, Kanadu a USA. Odhad dělíme podle velikosti jejich přebytků. Vnitrozemský odběratel využije jen dodavatele na stejné pevnině. Dřívější směry zůstávají dostupné. Z těchto podkladů nelze vyčíst skutečné bilaterální podíly ani kapacitu konkrétních přístavů. Přebytky bez odbytu mohou i nadále zvyšovat zásoby.

## Dovoz do Japonska

[Japonské ministerstvo zdravotnictví, práce a sociálních věcí v oddílu 5](https://www.mhlw.go.jp/topics/0101/tp0118-1.html) potvrzuje, že podle bilance roku 2000 pocházelo 60 % dodávané potravinové energie ze zahraničí. Tento podíl doplňuje údaj MAFF o soběstačnosti. Započtení dovážených krmiv a surovin i rozdíl mezi fiskálním a kalendářním rokem omezují jeho přesnost pro model přepravy. Používáme jej jako vodítko pro odhad měsíční průchodnosti. Vynásobení roční nabídky 38 112,666 jednotky podílem 0,60 a vydělení dvanácti dává 1 905,6333 jednotky za měsíc. Z podílu nelze určit čistý dovoz, změnu zásob ani přesný objem fyzických zásilek.

[Přehled obchodních partnerů WITS za rok 2000](https://wits.worldbank.org/CountryProfile/en/Country/JPN/Year/2000/TradeFlow/Import/Partner/ALL/Product/16-24_FoodProd) uvádí u skupiny HS 16–24 USA, Čínu, Thajsko, Francii a Jižní Koreu. Data zahrnují nápoje, krmivo a tabák, chybí část zemědělských produktů. Z hodnoty obchodů přebíráme jen seznam možných partnerů v [dávce k dovozu](../../data/research/inbox/m5-food-balances/japan-imported-calories-and-food-trade-partners-2000/packet.json). Jejich skutečné podíly na kaloriích a další partnery je třeba dohledat.

V původní síti vedlo do Japonska pět zahraničních spojů. Všechny končily v Tokiu a nabízely souhrnnou kapacitu 222,11 jednotky měsíčně. Ostatních 46 regionů nemohlo přímo nakoupit v zahraničí. Trh během měsíce nepřeprodává již dovezené zásilky. Původní kapacita přístavu navíc vycházela jen z počtu obyvatel vlastního regionu.

Nyní připadá každému japonskému regionu odhad kapacity podle podílu na poptávce. Mezi doložené partnery se rozdělí úměrně jejich výchozím měsíčním přebytkům na pevnině dostupné z hlavního přístavu. Korea má výchozí deficit, a proto jí nepřibývají další trasy. Dřívější směry obchodu zůstávají dostupné. Zatížení jednotlivých spojů se sčítá u odesílajícího a přijímajícího přístavu. Pouze u odhadnutých terminálů může tento součet zvýšit dosavadní kapacitu pro jídlo. Odběratelé sdílejí přístav se všemi ostatními spoji a veškeré dodávky dál závisejí na poptávce, zásobách, konkurenci a provozních omezeních.

### Ověření v simulaci

V běžných měsíčních uzávěrkách došlo k prvnímu zahraničnímu nákupu Japonska v srpnu 2000, kdy zásilky obdrželo všech 47 regionů. Dovoz i vývoz v tabulce počítají jen uskutečněné dodávky přes státní hranici. Sklizeň od druhého roku ovlivňuje reakce pěstitelů, počasí a vývoj produktivity. Všechny výsledky jsou v jednotkách jídla.

| Rok běhu | Poptávka Japonska | Sklizeň Japonska | Dovoz Japonska | Konečná zásoba Japonska | Vývoz USA do všech zemí | Konečná zásoba USA |
|---|---:|---:|---:|---:|---:|---:|
| 2000 | 38 148,27 | 15 245,07 | 5 848,17 | 16 293,55 | 3 270,52 | 121 562,42 |
| 2001 | 38 227,51 | 21 428,31 | 14 286,29 | 13 780,64 | 7 956,17 | 147 015,74 |
| 2002 | 38 305,38 | 22 121,55 | 16 577,87 | 14 174,68 | 9 304,52 | 155 141,18 |

Pro srovnání jsme stejných 36 měsíců přehráli bez položky `JPN.imports` v katalogu. Soběstačnost i ostatní výchozí podklady zůstaly stejné. Na původní síti činil dovoz Japonska ve druhém roce 1 230,84 a ve třetím roce 1 083,21 jednotky. Bez dodávky zůstalo postupně 28,0 % a 40,0 % poptávky. S novými vazbami se podařilo pokrýt celou poptávku v Japonsku i u pěti uvedených partnerů. Ve třetím roce se proti původní síti nepatrně zvýšil nedostatek v Nizozemsku, na Filipínách, ve Spojených arabských emirátech a v Jemenu, dohromady o 0,033 jednotky.

Ve druhém roce pokrylo Japonsko část potřeby čerpáním zásob. Konečný stav zásob USA po třech letech se proti kontrolnímu běhu snížil ze 172 218,72 na 155 141,18 jednotky. Americké zásoby i s novými trasami rostou a na konci třetího roku odpovídají 16,3 měsíce tehdejší poptávky. Před rozšířením na další velké vývozce je třeba doložit odbyt přebytků i skutečné počáteční zásoby.

## Singapur a Jižní Korea

V [dávce pro Singapur a Jižní Koreu](../../data/research/inbox/m5-food-balances/singapore-korea-food-import-dependence-and-suppliers-2000/packet.json) mají obě země odlišné podklady domácí výroby. Do hry vstupují v jediné jednotce jídla. V obou případech odhadujeme rovnoměrný měsíční průchod dělením zahraniční části roční nabídky dvanácti. Skutečné dodávky dále omezuje dostupná nabídka, poptávka a doprava.

| Země | Roční potřeba | Odhad domácího podílu | Výchozí sklizeň | Odhad měsíční průchodnosti |
|---|---:|---:|---:|---:|
| Singapur | 1 503,270 | 10 % | 150,327 | 112,74525 |
| Jižní Korea | 14 875,919 | 51 % | 7 586,719 | 607,43336 |

[Singapurské ministerstvo životního prostředí v srpnu 2000](https://www.nea.gov.sg/docs/default-source/cmd-documents/climate-change/initial-nc_21-aug-2000.pdf#page=14) odhaduje, že přibližně 90 % jídla spotřebovaného v zemi pochází z dovozu. Dokument neuvádí kalorický základ ani přesné období měření. Použití stejného podílu na národní dostupnosti energie za rok 2000 je kvalifikovaný odhad s nízkou jistotou. Podíl 10 % odhaduje domácí příspěvek v tomto roce. Stejně jako u přepočtů z MAFF k němu v prvním roce nepřidáváme další náhodný vliv počasí. Rozdílná energetická hustota, krmiva, zpracování, další vývoz a pohyb zásob mohou skutečný poměr změnit.

U Jižní Koreje odhad 49 % dovážené energie doplňuje do 100 % dobový podíl domácí kalorické produkce z MAFF. Rozdíl mezi zásobováním ze zahraničí a čistým pohybem fyzických zásilek se může projevit zejména u dovezených surovin.

Obchodní partnery jsme vybrali podle pěti největších částek ve sloupci roku 2000 v tabulkách USDA FAS pro zemědělské produkty určené spotřebitelům. Žebříčky mají vedle sloupce 2000 také sousední roky. Částky se nepřevádějí na kalorie ani objem zásilek. Každý trh využívá stejný výpočet rozdělení odhadované průchodnosti podle přebytků jako v japonském pilotu. Původní přístavní vazby zůstávají dostupné i pro země bez výchozího přebytku.

- Pro [Singapur, zpráva SN2007, tabulka C](https://apps.fas.usda.gov/newgainapi/api/Report/DownloadReportByFileName?fileName=Exporter+Guide+Annual_Kuala+Lumpur_Singapore_10-18-2002.pdf#page=13), jsou to Malajsie, Austrálie, USA, Čína a Francie.
- Pro [Jižní Koreu, zpráva KS2046, tabulka C](https://apps.fas.usda.gov/newgainapi/api/Report/DownloadReportByFileName?fileName=Exporter+Guide+Annual_Seoul+ATO_Korea+-+Republic+of_09-19-2002.pdf#page=18), jsou to USA, Čína, Austrálie, Kanada a Filipíny.

### Obchodní spojení přes korejskou hranici

Na společné pevnině se původně vytvořily také přímé pozemní trasy mezi oběma Korejemi. [Jihokorejské ministerstvo sjednocení](https://nkinfo.unikorea.go.kr/nkp/knwldg/view/relKnwldg.do?knwldgNo=456&menuId=KNWLDG_DICARY) uvádí v roce 2000 teprve dohodu o propojení, první dočasný silniční provoz od roku 2003 a běžný provoz po dokončení cest na konci roku 2004. [Statistika ministerstva](https://unikorea.go.kr/web/eng_unikorea/contents/statistics_traffic) vykazuje plavby už v období 1994–2000. [Správa přístavu Inčchon](https://www.icpa.or.kr/eng/content/view.do?contentKey=336&menuKey=1820) uvádí zahájení spojů do čínského Wej-chaje v září 1990 a Čching-taa v květnu 1993.

Ve výchozí síti potravin proto Jižní Korea obchoduje přes přístavy i se zeměmi na stejné pevnině. Změna vynechává automaticky vytvořené mezinárodní pozemní spoje. Zachovává ručně připravené trasy, vnitrostátní vazby i spojení přístavů obou Korejí. Konkrétní modelové přístavy a kapacity jsou odhady. Pozdější otevření silnic se ve hře samo nespouští.

### Omezení zásob a pomoci

Výchozí stav zásob zůstává odhadem do sklizně s provozní rezervou. [JICA, tabulky 7 a 8](https://openjicareport.jica.go.jp/pdf/11684727_01.pdf#page=40), uvádí u Singapuru pro období 1999/2000 zásobu 42 tisíc tun rýže a samostatně nouzovou rezervu rýže na 3–6 měsíců. Nelze z toho zjistit zásobu všeho jídla k 1. lednu. Čerpání odhadnutých zásob snižuje potřebu dovozu zejména v prvním roce. Převzaté podíly proto určují výchozí poměr domácího příspěvku a odhadované průchodnosti. Simulace nevyžaduje, aby se stejný podíl vždy dodal.

[Mise FAO a WFP z července 2001](https://www.fao.org/4/y1418e/y1418e00.htm) uvádí pro KLDR zvýhodněné dodávky ve výši 500 tisíc tun zajištěné Jižní Koreou. [USDA FAS, zpráva KS6034, strana 31](https://apps.fas.usda.gov/newgainapi/api/Report/DownloadReportByFileName?fileName=Grain+and+Feed+Annual_Seoul_Korea+-+Republic+of_03-31-2006.pdf#page=31), podle jihokorejského ministerstva sjednocení uvádí u úvěru z roku 2000 původ 200 tisíc tun v Číně a 300 tisíc tun v Thajsku. Poskytovatel úvěru se tedy lišil od místa původu nákladu. Pro zapojení této pomoci je třeba doložit termíny a zabránit dvojímu započtení s jinými dodávkami. Množství z úvěru nepřidáváme k jihokorejské sklizni.

### Srovnání po zapojení obou dovozců

Dva běhy po 36 měsíčních uzávěrkách vycházely ze stejného scénáře a stejných katalogů včetně singapurského přístavu SG-01. Lišily se pouze položkami SGP a KOR v katalogu jídla. V každém měsíci se objem odeslaného jídla shodoval s objemem přijatého jídla včetně přesunů uvnitř zemí. Tabulka uvádí jen zahraniční dovozy a všechny objemy ve společné jednotce jídla. V původní verzi obě země po celé tři roky pokryly potřebu bez dovozu.

| Země a rok simulace | Poptávka | Sklizeň | Dovoz | Konečná zásoba | Nedostatek |
|---|---:|---:|---:|---:|---:|
| Singapur 2000 | 1 518,43 | 150,33 | 280,29 | 478,09 | 0 |
| Singapur 2001 | 1 548,80 | 186,20 | 1 034,85 | 150,35 | 0 |
| Singapur 2002 | 1 561,75 | 180,91 | 1 293,71 | 102,07 | 38,84 |
| Jižní Korea 2000 | 14 916,18 | 7 586,72 | 1 384,01 | 7 062,33 | 0 |
| Jižní Korea 2001 | 15 001,74 | 10 286,03 | 3 837,22 | 6 183,84 | 0 |
| Jižní Korea 2002 | 15 077,19 | 11 179,33 | 4 387,74 | 6 673,72 | 0 |

Singapur pokryl v prvním roce přes tisíc jednotek poptávky ze zásob. V červnu až září třetího roku chybělo 2,49 % celoroční potřeby. Dosavadní odhad počáteční zásoby, sezónní rozložení plánovaných nákupů a podíly dodavatelů vyžadují další ověření.

Největší dopad na jinou zemi měla změna v KLDR. V prvním roce činil nedostatek v obou bězích 304,13 jednotky. Ve druhém vzrostl z 1,93 na 258,64 jednotky, tedy z 0,03 % na 3,61 % roční poptávky. Zásilky z Jižní Koreje v tomto roce klesly z 857,40 na nulu. Část rozdílu pokryl dovoz z Číny, který stoupl z 507,95 na 1 082,34. Vývoz z KLDR na jih se zvýšil z nuly na 38,72 jednotky. Vliv má současně změna odhadu jihokorejské sklizně i vyřazení automatických pozemních vazeb. Samostatnou historickou pomoc nelze z těchto tržních toků vyčíst.

Ve třetím roce byla poptávka KLDR v obou bězích pokryta. Ve všech zemích mimo oba nové dovozce vzrostl součet neuspokojené poptávky ve třetím roce o 0,087 jednotky, nejvíce na Filipínách o 0,071. Japonsko i Spojené státy zůstaly ve všech třech letech bez výpadku. Vývoz USA ve třetím roce vzrostl z 9 310,16 na 12 957,15 jednotky. Konečná zásoba USA klesla při srovnání běhů ze 154 965,39 na 148 582,70 jednotky.

## Japonská pomoc KLDR přes WFP

Tato část popisuje historický experiment. V běžné simulaci se pomoc schválená až po začátku hry neplánuje podle kalendáře. Potravinovou pomoc může vyvolat skutečná krize. Podrobnosti uvádí [kontrola ekonomických pravidel](world-autonomy/economy.md).

[Záznamy o pomoci](../../data/research/inbox/m5-food-balances/japan-wfp-north-korea-emergency-food-2000/packet.json) oddělují místo nákupu, financování a doručení. [Japonské ministerstvo zahraničí 17. března 2000](https://www.mofa.go.jp/announce/press/2000/3/317.html) uvádí příspěvek přibližně 3,84 miliardy jenů pro Světový potravinový program (WFP) na nákup přibližně 100 000 tun rýže v Japonsku. [Zpráva ze 7. srpna](https://www.mofa.go.jp/mofaj/press/kaiken/jikan/j_0008.html) potvrzuje japonské státní zásoby a 90 000 tun již předaných v rámci téhož závazku. [Říjnová rekapitulace](https://www.mofa.go.jp/announce/press/2000/10/1006.html) datuje první zásilku do května a dokončení přepravy do srpna. Samostatnou [pomoc 500 000 tun v roce 2001](https://www.mofa.go.jp/mofaj/gaiko/bluebook/2002/gaikou/html/honpen/chap01_03_04.html) pilot nezahrnuje.

Na tuto konkrétní zásilku se vztahuje převod [WFP a UNHCR, příloha III](https://www.unhcr.org/us/sites/en-us/files/legacy-pdf/3b9cbef7a.pdf#page=11) ve výši 360 kcal na 100 g. Objem 100 000 tun odpovídá 360 miliardám kcal, tedy 102,8571 jednotky jídla. Při rovnoměrném rozložení do čtyř měsíců vychází odhad stropu 25,7143 jednotky za měsíc. Stav k 7. srpnu ukazuje, že skutečná přeprava byla rychlejší než toto zjednodušení.

World 2000 poskytuje pomoc jen při přídělovém režimu a fyzicky nepokryté potřebě po sklizni, obchodu, doplnění zásob a ostatní pomoci. Po odečtení vývozu a předchozích darů musí v místě odeslání zbýt tři měsíční dávky včetně běžného měsíce. Do přebytku nevstupuje aktuální dovoz ani přijatý dar. Při změně správy odesílajícího nebo přijímajícího uzlu se výdej zastaví. Nevyužitý limit se nepřenáší. Rozhodnutí ani objem budoucích dodávek se na začátku hry neohlašují.

Hra používá zbývající kapacitu obchodní trasy JP-13 → KP-02 přes přístavy JP-13 a KP-08 a dostupnou námořní přepravu. Volba trasy i vnitrozemská distribuce na stejné pevnině podle podílů jednotlivých regionů na zbývajícím schodku jsou odhady. Přesná místa předání, distribuční omezení a ztráty ve vnitrozemí chybějí. Přijaté množství sníží zásobu dárce, vstoupí do spotřeby příjemců a využije přístavy na obou koncích. Do placeného obchodu se nepřičítá. Účty oceňují obě strany stejnou referenční cenou jídla. Příspěvek WFP v jenech se nepřipisuje příjemci jako další peníze.

U jihokorejského úvěru navíc [zpráva USDA FAS KS0107 z 2. října 2000](https://apps.fas.usda.gov/newgainapi/api/Report/DownloadReportByFileName?fileName=Food+Aid+to+the+North+Korea_Seoul_Korea+-+Republic+of_10-02-2000.pdf) rozlišuje přímé dodávky z Číny a Thajska a oddělený dar WFP. Uvedené měsíce říjen až prosinec byly plánem. Chybí měsíční skutečnost a v modelu by bylo třeba oddělit platební závazek od fyzických dodávek.

### Porovnání roku 2000 s pomocí a bez ní

Ve dvou bězích se stejnými katalogy a 12 běžnými měsíčními uzávěrkami se lišilo jen povolení této pomoci. Každý měsíc se ověřila shoda všech regionálních zásob po sklizni, obchodu, darech, spotřebě a ztrátách, rovnost světových nákupů s prodeji a přijaté pomoci s odeslanou i dodržení dostupných kapacit přístavů.

| Ukazatel v jednotkách jídla | Bez této pomoci | S pomocí |
| --- | ---: | ---: |
| Dary přijaté v KLDR ze všech zdrojů | 198,78 | 275,92 |
| Z toho z Japonska | 0 | 77,14 |
| Placený dovoz KLDR | 1 111,14 | 1 111,14 |
| Nepokrytá poptávka KLDR | 304,13 | 226,99 |
| Zásoba KLDR k 31. prosinci | 3 425,07 | 3 425,07 |
| Placený dovoz Japonska | 5 848,17 | 5 881,84 |
| Zásoba Japonska k 31. prosinci | 16 293,55 | 16 250,07 |

V květnu byl schodek nulový. Od června do srpna se využil měsíční limit 25,7143 jednotky. Pomoc se dostala do KP-04, KP-07, KP-09 a KP-10. V srpnu zůstalo dalších 74,42 jednotky stávající pomoci v ostatních regionech. Celoroční výpadek v KLDR klesl ze 4,27 % na 3,19 % poptávky. Japonsko se obešlo bez výpadku, v průběhu roku zvýšilo dovoz o 33,66 jednotky a jeho konečná zásoba se snížila o 43,48. Nejvíce vzrostl vývoz USA o 14,87 jednotky, Thajska o 7,60 a Číny o 5,88. Změna neuspokojené poptávky v každé další zemi byla v součtech z měsíčních výsledků zaokrouhlených na pět míst pod 0,001 jednotky.

## Regionální sklizně a středoevropský obchod

[Regionální výkazy Eurostatu](../../data/research/inbox/m5-food-balances/cze-svk-regional-crop-harvests-and-areas-2000-2001/packet.json) dávají pro rok 2000 osm českých a čtyři slovenské oblasti NUTS 2. Sklizeň obilovin při standardní vlhkosti používáme jako váhu pro rozdělení národního součtu jídla. V oblastech s více kraji odhadujeme jejich podíly podle územní rozlohy. Takové rozdělení nepostihuje rozdílnou výměru orné půdy. Regiony, které už mají ve scénáři vlastní vstupy, nejdřív odečteme od národního součtu.

| Oblast | Kraje v simulaci | Tisíce tun v roce 2000 |
|---|---|---:|
| CZ01 | CZ-10 | 42,3 |
| CZ02 | CZ-20 | 1 249,5 |
| CZ03 | CZ-31, CZ-32 | 1 161,1 |
| CZ04 | CZ-41, CZ-42 | 429,2 |
| CZ05 | CZ-51, CZ-52, CZ-53 | 935,9 |
| CZ06 | CZ-63, CZ-64 | 1 441,7 |
| CZ07 | CZ-71, CZ-72 | 839,8 |
| CZ08 | CZ-80 | 354,7 |
| SK01 | SK-BL | 113 |
| SK02 | SK-NI, SK-TA, SK-TC | 1 498 |
| SK03 | SK-BC, SK-ZI | 239 |
| SK04 | SK-KI, SK-PV | 351 |

Národní zásoby na začátku ledna zůstávají 2 814,795 jednotky v Česku a 1 058,118 na Slovensku. Stejně jako u [pražského pilotu](../../data/research/inbox/m5-food-balances/czsk-one-unit-food-balance-and-prague-market-pilot-2000/packet.json) má při odhadu místní zásoby stejnou váhu podíl obyvatel a podíl sklizně. Praha a Středočeský kraj si ponechávají původní hodnoty. Slovenské regionální výkazy dávají 2 201,0 tisíce tun proti národním 2 201,3 tisíce. Rozdíl v zaokrouhlení řešíme normalizací podílů, zachováváme jediný zásah srpnového sucha.

[Směrové výkazy](../../data/research/inbox/m5-food-balances/central-europe-food-goods-corridors-and-trade-gaps-1999-2001/packet.json) pro Česko, Slovensko, Polsko, Rakousko a Německo obsahují 20 směrů. Podle česko-slovenského pilotu přebíráme za každý směr šest samostatných obilných kategorií a právě jednu vybranou hmotnost `net-mass.opening-input` na každou kategorii. Zrcadlová hlášení i tržní hodnoty už se k ní nepřičítají. Použití společného koeficientu 0,571045 jednotky za tisíc tun i pro ostatní tři země je odhad s nízkou jistotou. Objem obilovin slouží jako zástupný ukazatel celého obchodu s jídlem.

Roční odhad 17,214 jednotky z Česka na Slovensko a 25,039 jednotky opačně i ostatní odhady dělíme dvanácti. Měsíční průměr přibližuje průchodnost ve hře, skutečné špičky a sezónnost zde neznáme. Modelové trasy dostávají poměrný díl podle původních kapacit. Pokud mezi zeměmi dosud spoj chyběl, propojí se region s nejvyšším odhadovaným přebytkem a region s největším schodkem na stejné pevnině. Trh stále vyžaduje skutečnou nabídku a poptávku. Vnitrostátní spoj ze Středočeského kraje do Prahy si ponechává kapacitu 29,412 jednotky za měsíc.

## Podmíněná regionální pomoc v roce 2000

Pro [národní přehledy přijaté pomoci FAOSTAT a WFP](../../data/research/inbox/m4-sanctions-aid/eth-eri-sle-food-aid-receipts-1999-2003/packet.json) nejdříve kontrolujeme shodu součtu podřízených položek s dvojicí souhrnných řádků. Pro převod na energii použijeme jen podřízené položky s dostupným koeficientem. V [primárních](../../data/research/inbox/m5-food-balances/pilot-cereals-fao-calendar-balances-1999-2001/packet.json) a [dalších bilancích FAO](../../data/research/inbox/m5-food-balances/pilot-fao-secondary-commodities-calendar-balances-1999-2001/packet.json) pěti zemí párujeme v každé zemi denní kcal na člověka s ročními kg na člověka. Součet spárovaných kcal krát 366 dělíme součtem odpovídajících kg. Výsledek přenesený do jiné země i formy zpracování je odhad.

Pro pšenici, mouku a bulgur používáme podklad pro pšenici. U ostatních obilovin vážíme kukuřici, ječmen, čirok a proso. Pro rýži používáme už zaevidovaných 360 kcal na 100 g podle WFP. U luštěnin, cukru a rostlinných olejů vycházíme z odpovídajících skupin v bilancích FAO. Vynecháváme blíže neurčené směsi, sušené ovoce, různé formy mléčných výrobků a nespecifikované položky. Ve hře jde stále o jedinou jednotku jídla. Roční energii převádíme na měsíční odhad dělením 3,5 miliardy a dvanácti.

| Země | Přijatá pomoc celkem v tunách | Měsíční odhad z převoditelných položek | Počet lidí ve výkazech |
|---|---:|---:|---:|
| Etiopie | 1 348 033 | 91,443461 | přes 10 000 000 |
| Eritrea | 245 288 | 17,080295 | 345 000 |
| Sierra Leone | 23 443 | 1,915298 | 946 000 |
| DR Kongo | — | — | přes 830 000 |
| Guinea | — | — | 284 000 |

[Zpráva OSN o situaci na začátku července 2000](../../data/research/inbox/m4-humanitarian/eth-eri-civilian-displacement-and-recovery-2000-2003/packet.json) obsahuje etiopský odhad počtu potřebných. [Výroční zprávy WFP](../../data/research/inbox/m4-sanctions-aid/eth-eri-sle-wfp-annual-operations-1999-2003/packet.json) rozlišují vnitřně vysídlené osoby v Eritreji, osoby závislé na pomoci v Sieře Leone a příjemce přídělů v DR Kongu a Guineji. Každý údaj vztahujeme k výchozí populaci dané správy. Podíl na aktuální měsíční potřebě ve hře omezuje rozsah tohoto programu. U minimálních počtů používáme zveřejněnou mez. Zejména v Eritreji tak pokrýváme jen část obyvatel. V DR Kongu a Guineji známe počty lidí, objem darů v tunách chybí. Počet lidí sám o sobě nezvyšuje zásoby.

Při měsíční uzávěrce lze pomoci nejvýše do rozsahu programu a tam, kde existuje také hmotnostní podklad, současně do odhadnutého měsíčního objemu. Už poskytnutá pomoc vyčerpává společný limit. Příjemce musí mít po sklizni a obchodu skutečný schodek. Dárce musí mít dostupné zásoby nad tři měsíční potřeby a volnou kapacitu existujícího pozemního spojení. Zboží dovezené nebo přijaté darem v témže měsíci dál nerozdává. Model volí dostupného dárce, země původu konkrétních historických nákladů nejsou doložené. Poskytnutá pomoc se oceňuje referenční cenou jídla a nepřipočítává se k placeným dovozům.

Údaje FTS o financování a závazcích ani 625 tisíc tun dodaných a 350 tisíc tun logisticky zprostředkovaných WFP v Etiopii nepřidáváme k národnímu přehledu příjmů. Překryvy nelze rozlišit po jednotlivých nákladech. Pozdější zprávy včetně Angoly 2002–2003 nepředurčují další herní vývoj.

### Kontrola potravinové bilance

Běžné uzávěrky sklizně roku 2000 ověřily roční součty všech třinácti srovnatelných zemí MAFF a české a slovenské sklizně. Kontrola zahrnovala původní dva kraje, Moravskoslezský a Bratislavský kraj i součet tří krajů západního Slovenska. Pro všech dvacet směrů byly dostupné trasy, protisměrné odhady mezi Českem a Slovenskem se shodovaly se součty jejich kapacit.

V lednové zátěžové zkoušce byly etiopské zásoby vyčerpány a dostupným dodavatelům zůstaly čtyři měsíční dávky. V porovnání dvou běžných uzávěrek se zapnutou a vypnutou regionální pomocí klesla neuspokojená poptávka o přijaté množství. Placený dovoz zůstal stejný. Dodávky se vešly do limitu i volné průchodnosti a součet přijaté pomoci odpovídal odeslané. Jde o zkoušku chování modelu při nedostatku. Průchodnost za celé historické období takto ověřit nelze.

## Použití ve hře

Příkaz `node scripts/prepare-food-opening.mjs` ověří převody a sestaví [národní katalog](../../data/catalogs/food-supply-2000.json). Národní roční potřeba se rozdělí do dvanácti měsíců a mezi regiony podle podílu na herní populaci. Při rozdílu mezi počtem obyvatel FAOSTAT a herní populací se tak zachová národní součet. Přítomnost lidí v jednotlivých měsících následně ovlivňuje poptávku podle pravidel simulace.

Vlastní bilance Česka, Slovenska a KLDR i jejich regionální vstupy mají přednost. U zbývajících 11 zemí používáme dosavadní odhad jedné jednotky jídla na 40 000 obyvatel měsíčně. Kromě tří dřívějších pilotů se úroveň odhadované sklizně a lednové zásoby odvíjí od kalibrované potřeby. Dosavadní pravidla pro sezónu sklizně a délku zásobování zůstávají stejná. Výchozí zásoby podle držitelů, skutečnou sklizeň, dostupnost mezi regiony ani kapacitu konkrétních obchodních tras nelze z národní dostupnosti energie zjistit.

[Zásoby USDA](../../data/research/inbox/m5-food-balances/pilot-usda-grain-marketing-year-stocks-and-yields-1999-2001/packet.json) mají odlišné hospodářské roky. V Egyptě například dvojice kalendářních let pouze vymezuje období, přesný zahajovací měsíc chybí. I u [čínské kukuřice](../../data/research/inbox/m5-food-balances/chn-maize-marketing-year-and-2001-usda-vintages/packet.json) je začátek v říjnu. Zásoby několika plodin k odlišným datům tedy nemění celkovou lednovou zásobu. U národních sklizní a cen v dílčích řadách zůstává riziko překryvu se souhrnnými bilancemi, krmivy a druhotným zpracováním. Budoucí sklizně, stav na konci roku a čerpání zásob jsou výsledkem simulace.

## Zbývající země podle herních kódů

- V Evropě zbývají AND, KOS, LIE, MCO, SMR a VAT.
- V Africe zbývá SAH.
- V Oceánii zbývají FSM, MHL, NIU a NRU.

V [souhrnu FAO za roky 2000–2002](https://www.fao.org/4/ae881e/ae881e00.pdf#page=77) chybí srovnatelná hodnota pro AND, MCO a SMR i pro všech pět výše uvedených zemí mimo Evropu. [Přehled FAO pro Tichomoří za roky 1999–2001](https://www.fao.org/4/ad452e/ad452e4j.htm) také ponechává u řady ostrovů hodnoty prázdné. Ani tabulka 12 v 51. ročence OSN samostatný přepočet zbývajících jedenácti správ neumožňuje. Tyto mezery se ve hře nepřevádějí na nulovou poptávku.

U LIE [švýcarská metodika potravinové bilance](https://www.sbv-usp.ch/fileadmin/sbvuspch/06_Services/Agristat/m106-01_Methode_Nahrungsmittelbilanz_2008_2014-08-19.pdf#page=14) upozorňuje na společné celní území a nejednotné zachycení domácí produkce Lichtenštejnska. Z této bilance nelze jeho spotřebu samostatně vyčíst.

U KOS se [rozvaha FAO a WFP pro hospodářský rok 2001/2002](https://www.fao.org/4/y1578e/y1578e00.htm) týká pouze části potravin. Údaj o pšenici a mouce nelze použít jako celkovou dostupnost nebo počáteční zásobu jídla. V případě SAH se [příděly ve zprávě WFP](https://executiveboard.wfp.org/document_download/WFP-0000030348#page=6) vztahují k uprchlickým táborům v Alžírsku. [Průzkum domácností Marshallových ostrovů](https://rmi-data.sprep.org/resource/878/download/file#page=15) je za roky 2019 a 2020 a sleduje spotřebu domácností. U všech tří údajů by přenos na území a období hry vyžadoval další předpoklady.
