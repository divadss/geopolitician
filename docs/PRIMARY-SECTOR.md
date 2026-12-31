# Zemědělství, lesnictví a rybolov ve World 2000

## Měsíční uzávěrka

`PrimarySector.Prepare` načte poslední uzavřené účty a platné pokyny kabinetu. Změny půdy, hospodaření, rybí produkce a zásoby dříví počítá pro každý region. Přeshraniční vypořádání dusíku, krmiv a kulatiny sdílí dopravní síť a pravidla omezení obchodu s trhem surovin. `FoodMarket` pak vyřídí spotřebu, přepravu a doplnění zásob. `RegionalEconomy` uzavře účty domácností a skladů. `PrimarySector.Publish` sečte výsledky podle skutečné hospodářské správy regionů.

Lidská spotřeba, skladování, pomoc a přeprava používají jednu jednotku jídla. Rostlinná výroba, živočišná výroba a ryby jsou rozklad jedné dodávky. Otevírací kalendář roku 2000 zachovává už kalibrovaná množství včetně jejich sezónnosti. Od dalšího roku se živočišná složka a ryby dodávají průběžně. Krmné obilí tvoří samostatný výrobní vstup v kt. Otevírací potravinová bilance už jeho použití zohledňuje. Suroviny jsou součástí existujících průmyslových a zemědělských faktur. Fyzické dodávky se nepřičítají podruhé k HDP.

V běžném světě nejsou časované šoky. Stav půdy následuje region i při změně hranic. Pravidla hospodaření se odvozují od aktuální správy a mandátu. Ve starších uložených hrách bez těchto účtů se chybějící údaje doplní z výchozích podkladů při uzávěrce. Předchozí historie se nedopočítává.

Od druhého roku mají přednost při uskladnění starší zásoby po odečtení spotřeby a odeslaných dodávek. Domácí spíže mohou pokrýt nejvýše 35 % měsíční potřeby nad kapacitu skladů. Kvalitnější sklady omezují ztráty uvnitř. U nové dodávky mimo sklad odhadujeme manipulační ztrátu na 0,9 %. Pokud přebytek zůstane bez ochrany do dalšího měsíce, ztrácí 20 % za měsíc. U smíšené zásoby to odpovídá zhruba třem měsícům do ztráty poloviny objemu. Všechny ztráty vstupují do stejné bilance jídla i v rozehrané hře.

Při poslední uzávěrce se pro krizová opatření posuzují dvě situace. První vyžaduje současně produkci pod 93 % potřeby a zásoby na méně než 1,8 měsíce. Druhá nastává při nejméně 10 % neuspokojené spotřeby, třeba když vnitrostátní překážky brání rozvozu. Kabinet s mandátem pak sníží strop vývozu na 25 % a cíl rezerv zvýší alespoň na 60 dní. Protesty zemědělců ovlivňují podporu vlády a rozhodování firem. Při nadúrodě a nízkých výkupních cenách samy o sobě vývoz neomezují.

Při nedostatku se po odbavení námořních zásilek znovu rozdělí zbývající pozemní kapacita. Nevyřízená spotřeba všech regionů má přednost před doplněním skladů. Dodavatel může nedoručené zboží znovu nabídnout, ale žádná další objednávka nesmí obejít platnou vládní ochranu dvou měsíců spotřeby ani znovu využít již prodanou zásobu.

## Podklady a jednotky

`python3 scripts/prepare-primary-2000.py KATALOG` vytvoří [vstupy](../data/catalogs/primary-2000.json) z místní kopie ročníku 2000. Skript používá číselník ISO 3166 v balíčku iso-codes. Obsahuje i území, která scénář sdružuje. Z 225 záznamů má 210 výměru zemědělské půdy, 206 lesy, 208 rybí produkci, 196 těžbu dřeva, 167 spotřebu dusíku a 171 energetickou hodnotu stravy. Čísla se vztahují na zdrojový katalog.

* Světová banka, [příklad ročního dotazu](https://api.worldbank.org/v2/country/all/indicator/AG.LND.ARBL.HA?date=2000&per_page=400&format=json). Pro každý kód ulož odpověď jako `KÓD.json`. Půda využívá AG.LND.ARBL.HA, AG.LND.AGRI.K2, AG.LND.CROP.ZS, AG.LND.TOTL.K2 a AG.LND.FRST.K2. Rybí produkce a akvakultura využívají ER.FSH.PROD.MT a ER.FSH.AQUA.MT. Intenzita hnojení vychází z AG.CON.FERT.ZS.
* FAOSTAT, [lesnictví](https://bulks-faostat.fao.org/production/Forestry_E_All_Data_%28Normalized%29.zip) jako `timber.zip`, [živiny](https://bulks-faostat.fao.org/production/Inputs_FertilizersNutrient_E_All_Data_%28Normalized%29.zip), [hodnota produkce](https://bulks-faostat.fao.org/production/Value_of_Production_E_All_Data_%28Normalized%29.zip) a [historické bilance potravin](https://bulks-faostat.fao.org/production/FoodBalanceSheetsHistoric_E_All_Data_%28Normalized%29.zip). U posledních tří souborů stačí zachovat začátek názvu. Při aktualizaci ověř ročník, kód položky i jednotku. Skupina 2960 představuje vodní živočichy, 2948 je mléko.
* Orná půda, trvalé kultury, pastviny a lesy jsou v hektarech. Trvalé kultury tvoří podmnožinu polí a sadů. Zemědělská plocha se rozděluje podle výchozího využití půdy a fyzického atlasu. Čtyřicet iterací vyrovnává součty vůči národnímu cíli a ploše regionu. Při rozporu má přednost skutečná plocha mapy. Chráněná plocha a mladé porosty jsou podmnožiny lesa.
* Rozdělení orné půdy a pastvin, hustota a stáří stromů, počáteční kapitál farem, kapacity, sklady a regionální struktura výroby jsou odhady. Chybějící užití dusíku vychází z 41 kg na ha polí, náhradní krmná dávka ze 120 kg obilí na obyvatele ročně, ryby ze 6 kg na obyvatele. Počáteční zásoba vstupů je 1,5 měsíce poptávky. Dovoz i výrobu ovlivňuje dostupnost obchodních cest a vstupů.
* Těžba a objem na pni jsou v m³. Výchozí těžbu z lesa omezujeme na 6 m³/ha za rok. Zbytek vykázané produkce připadá na dřeviny mimo les až do 5 m³/ha zemědělské půdy. Jde o kalibrační předpoklady. Objem vytěžený mimo les se neodečítá ze stromů na lesní půdě. Rostoucí a poškozené porosty mají vlastní bilanci. Změna zásob uhlíku ve dřevě používá 0,245 t C/m³. Nezahrnuje uložení uhlíku ve výrobcích.
* Rybolov má společný objem v tunách. Pobřeží a přístavy určují mořský podíl, vodní plochy a osídlení podíl vnitrozemí. Akvakultura je již v celkovém objemu. Počet pracovních míst je omezen zaměstnaností v zemědělství. Licence představují příjem od zahraničních provozovatelů. Druhy, jednotlivá plavidla a jejich trasy model nesleduje.

## Ověření

V kořeni repozitáře po sestavení Release spusť obě varianty.

```sh
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll rural-audit data/scenarios/00-world.json 42 48 all > /tmp/primary-42.csv
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll rural-audit data/scenarios/00-world.json 2047 48 all > /tmp/primary-2047.csv
```

Každé semeno má vlastní první rok. Z téhož konce roku pokračuje běžný svět i pět samostatných větví. Denní postup používá běžný herní engine. Test zasahuje jen do popsaných vstupů. Sloupce `food`, `consumed`, `need` udávají produkci, skutečnou spotřebu a potřebu za měsíc. `cut`, `imports`, `exports` popisují kulatinu. `catch` je veškerá rybí produkce v tunách. `days` přepočítává zásoby na třicetidenní měsíc. Záporné hodnoty, chybějící uzávěrky, porušení mezí půdy, nesoulad zásob dřeva, výroby jídla nebo mezistátních dodávek ukončí test chybou.

```sh
python3 scripts/check-primary.py /tmp/primary-42.csv /tmp/primary-2047.csv
```

Porovnávej vždy stejné měsíce stejného semene. Všechny větve používají stejný stav po prvních dvanácti měsících. Tabulka uvádí roční součty toků a koncové stavy zásob.

| Větev | Doba od rozdělení | Podnět |
| --- | --- | --- |
| control | 36 měsíců | Běžný vývoj světa |
| fertiliser | 12 měsíců | Dostupnost nerostných vstupů do výroby hnojiv na 28 % |
| oil | 12 měsíců | Cenový index ropy a paliv 2,2 a dostupnost produktů 62 % |
| drought | 24 měsíců | Srážkový index 0,48 a stres suchem 0,92 |
| clearing | 36 měsíců | Každý leden převod 3 % dostupného dospělého lesa na pole a odebrání odpovídajícího dříví před uzávěrkou |
| war | 12 měsíců | Velká koaliční válka z běžného scénáře `WarSeries.world` |

## Co kontrolovat při změně modelu

Čísla v tomto přehledu slouží jako kontrolní seznam pro údržbu. Příbuzné výpočty sdílejí účty a probíhají ve stejném průchodu regiony.

| Oblast | Kontrolované veličiny a chování | Hlavní implementace |
| --- | --- | --- |
| Půda | 1. výměra regionu, 2. orná půda, 3. trvalé kultury, 4. pastviny, 5. les, 6. zástavba, 7. volná půda, 8. růst sídel, 9. expanze polí, 10. respektování chráněných ploch | PrimarySector, PrimarySector.Farms |
| Voda a půda | 11. závlahy, 12. čerpání, 13. spotřeba elektřiny, 14. podzemní voda, 15. konkurence měst, 16. konkurence průmyslu, 17. úrodnost, 18. eroze, 19. zasolení, 20. odpočinek půdy | PrimarySector.Farms, PowerMarket, WorldEngine.Society |
| Rostlinná výroba | 21. kalendář sklizní, 22. více sklizní, 23. osivo, 24. mechanizace, 25. zavádění postupů, 26. pozdní mráz, 27. nadbytek srážek, 28. sucho, 29. oteplení podle polohy, 30. lokální výpadky | FoodMarket, PrimarySector.Month |
| Farmy | 31. malé farmy, 32. věková struktura pracovníků, 33. vzdělání, 34. sezonní práce, 35. migrace, 36. odvody do armády, 37. výkupní ceny, 38. provozní náklady, 39. úvěry, 40. zadlužení | PrimarySector.Farms, RegionalEconomy |
| Výrobní vstupy | 41. plyn, 42. výroba dusíku, 43. dostupnost fosfátů, 44. dostupnost draslíku, 45. návaznost na hnojiva, 46. palivo, 47. výroba krmiv, 48. nákup krmiv, 49. zásoby vstupů, 50. obchodní ceny | PrimarySector.Month, MaterialMarket |
| Živočišná výroba a přístup k jídlu | 51. velikost stád, 52. pastva, 53. nákazy, 54. obnova stád, 55. průběžná produkce, 56. jedna potravinová bilance, 57. kapacita skladování, 58. ztráty ve skladech, 59. nákupy z obav, 60. domácí zásoby | PrimarySector.Farms, FoodMarket, RegionalEconomy |
| Obchod a krize | 61. dlouhodobé dodávky, 62. okamžitý nákup, 63. omezení přístavů, 64. alternativní objednávky, 65. cla, 66. blokády, 67. vojenská okupace, 68. škody na farmách, 69. obnova, 70. odlišení domácích převozů | MaterialMarket.Contracts, WorldCalibration.FoodTrade, PrimarySector.Publish |
| Lesy | 71. zásoba na pni, 72. přírůst, 73. zalesnění, 74. ročníky výsadby, 75. dosažení mýtního věku, 76. změna uhlíku, 77. požáry, 78. škůdci, 79. polomy, 80. kalamitní těžba | PrimarySector.Forest |
| Dřevo | 81. kapacita těžby, 82. dopravní dostupnost, 83. nelegální těžba, 84. poplatky, 85. dřeviny mimo les, 86. řezivo, 87. buničina, 88. papír a recyklace, 89. palivové dříví a biomasa, 90. vazba na stavebnictví | PrimarySector.Month, WorldEngine, PowerGridMarket, MaterialMarket |
| Ryby a sociální dopady | 91. mořský podíl, 92. vnitrozemí, 93. akvakultura, 94. obnova rybích populací, 95. pracovní místa a hodnota produkce, 96. platby za licence, 97. úpadky farem, 98. protesty, 99. podpora vlády, 100. dopad na zaměstnanost | PrimarySector.Farms, LicenceIncome, EnterpriseEconomy, WorldEngine |
| Kabinet | 101. rezervy, 102. omezení vývozu, 103. krizový mandát, 104. podpora farem, 105. podpora nafty, 106. závlahy a stroje, 107. osivo a sklady, 108. těžba a ochrana, 109. výsadba a pily, 110. rozsah licencí | WorldEngine.Rural, RuralPolicy |
| Přehledy a ověření | 111. soběstačnost, 112. dny zásob, 113. dovozní závislost, 114. dodavatelé, 115. regionální bilance, 116. historie, 117. mapa, 118. žebříčky, 119. kontrola uzávěrek, 120. párové srovnání světa a šoků | RankingViews, RuralPanel, RuralAudit, check-primary.py |

## Naměřená kalibrace

Pro oba světy prošlo 144 měsíčních uzávěrek na semeno, celkem 57 024 řádků za země a 999 360 regionálních uzávěrek. Zahrnuje to čtyřletou kontrolu a pět větví po společném úvodním roce. Společný rok se počítá pouze jednou. Kontroly zásob, ploch, obchodních toků a součtu tří příspěvků k jídlu prošly pro každý měsíc.

V tabulce je produkce a spotřeba v procentech součtu světových potřeb za uvedený rok. Scénáře porovnáváme s kontrolou téhož ročníku. Všechny řádky v této tabulce byly naměřeny před následnou změnou dostupnosti náhradních objednávek.

| Větev a rok | Produkce 42 | Spotřeba 42 | Produkce 2047 | Spotřeba 2047 |
| --- | ---: | ---: | ---: | ---: |
| Běžný 2000 | 97,53 | 99,95 | 98,40 | 99,95 |
| Běžný 2001 | 101,69 | 99,86 | 100,38 | 99,82 |
| Hnojiva 2001 | 90,67 | 99,46 | 89,61 | 99,69 |
| Ropa 2001 | 94,21 | 99,66 | 93,05 | 99,76 |
| Válka 2001 | 101,52 | 99,74 | 100,19 | 99,75 |
| Sucho 2001 | 74,61 | 98,38 | 73,98 | 98,83 |
| Běžný 2002 | 100,48 | 99,30 | 99,12 | 98,87 |
| Sucho 2002 | 71,57 | 83,24 | 70,79 | 82,43 |
| Běžný 2003 | 103,25 | 98,25 | 103,58 | 98,22 |
| Převod lesa na půdu 2003 | 108,58 | 98,86 | 108,68 | 98,90 |

Válečný scénář snížil zahraniční dodávky jídla z 87 444 na 75 756 a z 85 086 na 74 083 jednotek. Ropný šok snížil roční celkovou produkci ryb ze 137,3 na 107,9 a ze 137,4 na 108,0 mil. tun. Produkce dřeva klesla zhruba z 3,55 na 2,40 mld. m³. Ve třetím roce převodů lesa chybělo v obou světech přibližně 333 mil. ha lesa vůči kontrole. Tento zásah je úmyslně krajní. Převod v testu vyjímá objem před uzávěrkou, takže nevytváří prodejní příjem.

### Opravy a ověření

* V prvním průchodu se zemědělská produktivita přizpůsobovala příliš pomalu. V roce 2002 dosahovala výroba jen 96,02 % a 94,65 % světové potřeby. Přenos technologií, vzdělání, financování a osivo teď mění produktivitu podle místních možností.
* Při připsání celé vykázané těžby lesům v Egyptě došlo dříví během prvního roku. Omezení podle plochy a oddělení dřevin mimo les zachovaly v obou světech na konci prvního roku zhruba 714 tisíc m³ na pni.
* Obchodní statistika rozlišuje přesun uvnitř země a zahraniční dodávku. Produktivita polí započítává jen rostlinnou složku. Výroba na začátku neúplného roku může v sezónních oblastech zůstat nulová až do sklizně.
* V původním výpočtu mohl jen vybraný okruh odběratelů využít další objednávky nad běžný smluvní objem. Nově rozhoduje existence smluvního podílu dovozu u generovaného mezinárodního spojení. Pevně zadané trasy a skutečná kapacita přístavů zůstávají omezením.
* Po opravě dovozu jsme zopakovali běžnou čtyřletou větev s oběma semeny. Ve druhém roce se pokrytí spotřeby v Singapuru zvýšilo z 82,90 % a 83,06 % na 100 % v obou světech. V Jordánsku z 89,32 % a 91,12 % na 100 %. Objednávky soutěží o stejné dodávky. U Švédska při semeni 42 bylo pokrytí ve druhém roce o 0,58 procentního bodu nižší. Počet kombinací země a měsíce se zásobou pod dva dny klesl ve čtvrtém roce ze 106 na 86 a z 95 na 73. Nedostatky v některých regionech přetrvávají.
* Souhrnný růst sklizně zůstává pro scénáře bez fyzického atlasu. Záznam o poslední ztrátě polní úrody se při průběžných dodávkách živočišné produkce a ryb mezi sklizněmi nepřepisuje.

| Rok po úpravě objednávek | Produkce 42 | Spotřeba 42 | Produkce 2047 | Spotřeba 2047 |
| --- | ---: | ---: | ---: | ---: |
| 2000 | 97,53 | 99,96 | 98,40 | 99,96 |
| 2001 | 101,68 | 99,91 | 100,37 | 99,87 |
| 2002 | 100,45 | 99,38 | 99,08 | 98,96 |
| 2003 | 103,22 | 98,38 | 103,59 | 98,30 |

Tyto dva běhy ověřují citlivost na zvolené vstupy a vnitřní účetní vazby. Samy o sobě nestačí k určení historické pravděpodobnosti krizí. Přesnost zásob na pni, regionálního rozdělení dovozu a dopadů mnohaletého sucha je omezená použitými odhady.
