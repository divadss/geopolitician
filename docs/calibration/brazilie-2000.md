# Brazílie a další vývozní ekonomiky ve World 2000

## Rozsah

Zahraniční investice, riziková přirážka, měnový tlak, poptávka odběratelů
a komoditní cyklus se počítají pro Brazílii, Argentinu, Chile, Peru, Kolumbii,
Mexiko, Indonésii a Jihoafrickou republiku. Vstupy z předchozího měsíce
zabraňují závislosti na pořadí uzávěrek. Zahraniční poptávka váží růst
odběratelů podle fakticky dodaného průmyslového zboží. Vliv komodit vychází
z nákladů na materiál a růstu hlavních odběratelů. Citlivost měny a obchodu
je kalibrační odhad. Pevný kurz nadále podléhá existujícím pravidlům měnové
krize. Tlak na odliv kapitálu mění poptávku po portfoliových investicích
jen jednou. Příchozí přímé investice jsou financované projekty. WDI uvádí
čisté toky včetně odprodejů a záporných hodnot, proto jde o orientační srovnání.

## Brazilské regiony a energie

- Výchozí počty obyvatel a podíly HDP zachovávají existující regionální
  podklady. [IBGE](https://www.ibge.gov.br/biblioteca/visualizacao/periodicos/2/bn_2003_v11.pdf)
  je podkladem pro rozdělení HDP. V [katalogu](../../data/catalogs/brazil-2000.json)
  jsou odhady relativní specializace, aktivity, nezaměstnanosti, průmyslu,
  zemědělství a výzkumu. Kalibrace zachovává národní zaměstnanost a pracovní sílu.
- Dvě hlavní sklizně a průběžná část 38 % rozdělují jednu roční produkci.
  Výchozí zásoba překlene první sklizeň. Propustnost závisí na bodovém
  pokrytí dálnicemi a železnicí, splavnosti a vytížení vývozních tras.
  Dlouhé sucho zdražuje i říční přepravu. Změny lesa se nesimulují.
- Pro Paraná, São Francisco a Amazonii model používá odhadované váhy
  63 %, 16 % a 21 % brazilské vodní kapacity. Počáteční zásoba odpovídá
  dvěma měsícům provozu. Každý měsíc se v TWh eviduje přítok, využití,
  přeliv a zůstatek. Oba státy sdílejí hydrologii povodí Paraná.
  Národní výrobní kapacity již zahrnují podíly na Itaipú. Přenos přebytků
  z Paraguaye má v modelu smluvní objem 3,2 TWh měsíčně po 20 let.
  Objem a délka smlouvy jsou zjednodušením podle řádu historických toků,
  nikoli přesným přepisem právních závazků. Fakturují se skutečné dodávky.
- Dluh regionů vůči federaci je vnitrovládní. Vlastní a sdílené příjmy,
  čisté přerozdělení a nové půjčky pokrývají služby, úrok a splátky.
  Regionální dluh se nepřičítá podruhé k dluhu země. Jde o odhady
  podle velikosti hospodářství, míry urbanizace a finančního tlaku.
  Výběr daní závisí na neformální zaměstnanosti. Cílená pomoc rodinám
  se hradí v peněžních transferech a ovlivňuje neformální bydlení.
  Dostupnost školy, zdravotnictví a místních služeb ovlivňuje její dosah.

## Volby a exekutiva

První kolo volby prezidenta probíhá první říjnovou neděli. Bez nadpoloviční
většiny se dva vedoucí kandidáti utkají poslední říjnovou neděli.
[Ústava](https://www.planalto.gov.br/ccivil_03/constituicao/constituicao.htm)
a [volební zákon](https://www.planalto.gov.br/ccivil_03/leis/l9504compilado.htm)
jsou podkladem pro kalendář a způsob přepočtu. První kandidátka používá
váhy z katalogu competitive-ballots.json. Ve 27 obvodech se rozděluje
513 mandátů podle velikostí z roku 2002. Změna územního složení obnoví
obecný přepočet. Společné kandidátky v roce 2002, přenos popularity
prezidentské kampaně a preference v rámci kandidátky jsou aproximace.
Simulace nesleduje každého kandidáta zvlášť. Historické mandáty slouží
k porovnání. Prezident vyjednává podporu jednotlivých stran. Koaliční
většina, program, ministerstva, hlasování a vládní krize jsou oddělené
od přímého prezidentského mandátu.

## Ověření

Spustit z kořene repozitáře samostatným procesem pro každou variantu.

```sh
dotnet run --file scripts/brazil-audit.cs -c Release -- base
dotnet run --file scripts/brazil-audit.cs -c Release -- other
dotnet run --file scripts/brazil-audit.cs -c Release -- shock
dotnet run --file scripts/brazil-audit.cs -c Release -- fdi
```

Každý běh postupuje po dnech s událostmi od ledna 2000 po uzávěrku
prosince 2004 a vypíše 60 měsíčních pozorování pro každou z 12 zemí.
Základ a zátěžové testy používají semeno 2000, alternativní běh 2027.
Varianta shock od června 2001 do února 2002 odebere 20 % tehdejšího
výkonu brazilských vodních elektráren. V březnu se vrátí stejná absolutní
kapacita. Varianta fdi od ledna 2001 sníží váhu příchozích investic
z 0,04766 na 0,02383 pouze v paměti zkušebního procesu.

[Srovnání za rok 2004](brazilie-2004.csv) obsahuje původní běh, nový základ,
referenci a tři varianty. Historické hodnoty pocházejí z lokálních dat
[WDI](https://data.worldbank.org/indicator/) a [OWID Energy](https://github.com/owid/energy-data).
Prázdné pole znamená chybějící referenci. Dvě semena nestačí pro odhad
pravděpodobnosti krizí.

| Ukazatel | Jednotka a metoda |
| --- | --- |
| growth | Kumulativní změna ročního reálného HDP od roku 2000 v % |
| pop, life | Červnová populace v milionech a naděje dožití v letech |
| unemp, infl | Průměrná nezaměstnanost a meziroční inflace v % |
| rate | Roční průměr domácí měny za USD |
| imports, exports, balance, invest, reserve | Miliardy běžných USD, rezervy bez zlata na konci roku |
| power, hydro, net | Výroba elektřiny, vodní výroba a čistý dovoz v TWh |
| short, foodself | Neuspokojená poptávka po elektřině a poměr sklizně ke spotřebě v % |
| fert, mort | Živě narození a zemřelí na tisíc obyvatel |

## Zátěžové testy

Za devět měsíců omezení vodních elektráren klesla jejich výroba z 230,98 na
184,81 TWh. Nepokrytá část poptávky vzrostla z 3,31 % na 16,36 %. V druhém
testu se v roce 2001 snížil objem příchozích investic z 19,05 na 9,62 mld. USD.
Jde o reakce na uměle zadané změny vstupů. Zkouška výkonu neověřuje přesný
průběh sucha v Brazílii v roce 2001.

## Výsledek základního běhu za rok 2004

| Brazílie | Původní verze | Po úpravě | Historie |
| --- | ---: | ---: | ---: |
| Růst reálného HDP od roku 2000 v % | 12,34 | 12,42 | 11,76 |
| BRL za USD | 2,09 | 2,96 | 2,93 |
| Obchodní saldo v mld. USD | −8,47 | 20,94 | 22,84 |
| Příchozí investice v mld. USD | 49,06 | 19,08 | 18,16 |
| Rezervy bez zlata v mld. USD | 58,00 | 51,63 | 52,46 |
| Nezaměstnanost v % | 10,80 | 11,16 | 10,07 |
| Inflace v % | 9,56 | 9,05 | 6,60 |
| Výroba elektřiny v TWh | 425,23 | 378,73 | 387,49 |
| Čistý dovoz elektřiny v TWh | 7,31 | 35,33 | 37,38 |

Při stejném semeni se v souboru 12 zemí zmenšila průměrná absolutní
chyba obchodního salda z 9,51 na 6,98 mld. USD a čistého dovozu elektřiny
ze 4,13 na 1,79 TWh. Chyba kumulativního růstu se zvýšila z 3,29 na
3,97 procentního bodu. V Peru a Chile se do růstu příliš silně přenáší
zlepšení podmínek pro vývoz. Argentinská měnová krize v základním běhu
nenastala. Přesnější saldo Brazílie také částečně zakrývá podhodnocení
obou hrubých obchodních toků.

V každé ze čtyř variant se uzavřely bilance paliv a všech tří povodí.
V deseti kontrolních měsících každé varianty byly ověřeny přenos dluhu,
rozpočet každého regionu, nulový součet přerozdělení a zbývající délka
smlouvy s Paraguayí. Sněmovna po volbách 2002 měla 513 mandátů ve
27 obvodech. V základním běhu se 11 stran dostalo do sněmovny oproti
19 v historických datech. Nová prezidentská koalice získala podporu
282 poslanců při potřebné většině 257.
