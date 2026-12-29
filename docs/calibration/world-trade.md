# Obchod a devizové rezervy ve World 2000

Na tento rozbor navazuje [kalibrace devizových rezerv a produktivity práce](world-reserves-productivity.md).

Tato kontrola navazuje na [kalibraci veřejných rozpočtů, růstu a rezerv](world-macro.md). Porovnává stejných 198 výchozích správ v letech 2000–2025. Podklad tvoří [historické řady](world-reference.csv), [doplňující údaje](world-supplement.csv) a [výchozí obchodní podíly](../../data/catalogs/commerce-2000.json). Simulace používá koeficienty společné pro ekonomické skupiny. Jde o odhady pro model. Země nedostávají předem zadaný výsledek ani datum měnové změny z kontrolního období.

## Obchodní příležitosti

V původním výpočtu rostla nabídka ostatního zboží a služeb násobením výchozího podílu na produkci. Pokud na začátku připadl všechen vývoz na samostatně modelované položky, zbývající podíl byl nulový. Další investice v této části trhu už nemohly přinést nové výrobky.

Po úvodním pětiletí mohou firmy využít opakované dodavatelské vztahy. Rozsah příležitostí závisí na podílu investic, otevřenosti trhu a existujícím objemu obchodu v poměru k HDP. Velmi otevřené ekonomiky mají menší prostor pro dodatečný růst stejného obchodu. Pokud ostatní vývoz na začátku nedosáhl 18 % výkonu, část rozdílu mohou zaplnit nové výrobky. Při plném zapojení činí tento podíl nejvýše 65 % rozdílu u surovinových a zemědělských ekonomik a 18 % u ostatních. Samotné zvýšení kapacity nepřináší zemím příjem. Teprve uhrazená dodávka se objeví jako vývoz jedné a dovoz druhé země. Platí stávající pravidla pro financování, sankce, dostupnost vstupů a poptávku.

Předchozí průmyslová dodávka dává dodavateli výhodu u fyzické části nové objednávky. Běžný koš zahrnuje 18 % služeb, samostatné objednávky strojů a náhradních dílů jsou celé hmotné. Výpočet mění jen váhu při hledání dodavatele. Limity nabídky, dostupné prostředky, blokované trasy a skutečně uhrazené faktury zůstávají v platnosti.

## Měnový režim

Při výpočtu změny volně pohyblivého kurzu používá měnový trh poslední dostupnou meziroční inflaci uživatelů dolaru ve hře. Váhou je nominální produkt v dolarech. Bez uzavřeného roku zůstává dlouhodobý předpoklad 2 % ročně. Pozorovanou změnu omezujeme pro cenová očekávání do pásma osmi procentních bodů kolem této hodnoty a převádíme na měsíční tempo. O kurzu měn s pevným závazkem dál rozhoduje jejich kotva. Obchodní smlouvy se při měsíční změně měnového kurzu zpětně nepřeceňují.

Přistoupení k EU dříve stačilo k tomu, aby se stabilní měsíce mohly automaticky započítat do přípravy na euro. Nyní se před spuštěním dvouletého sledování kurzu kontroluje podpora integrace u politických stran, podpora veřejnosti a institucionální připravenost. Noví členové mají před vstupem do mechanismu dva roky na přípravu. Při rozhodnutí o převodu se souhlas vyhodnotí znovu. Malý domácí trh zvyšuje modelovaný přínos společné měny. Jde o zjednodušený model politického rozhodování. Bodové hranice a přípravné období jsou parametry hry. Řecko začíná s již probíhající přípravou. Pro původní měnu zůstává zachována účetní jednotka. Při vyhodnocení přechodu proto interní audit uvádí i datum skutečného schválení eura ve hře.

## Devizová likvidita

Část příjmů při dostatečném krytí dovozu mohou držet soukromé subjekty. Po vypořádání měsíce může stát přesunout do dlouhodobějších aktiv až 15 % rezerv nad hranicí potřebné likvidity. Hranice vychází z vyššího z dvojice údajů o dovozu, tedy průměru posledního uzavřeného roku a vyhlazené současné poptávky. U pevného kurzu nebo kurzového pásma počítáme se šesti měsíci dovozu. U vyspělých ekonomik s plovoucím kurzem závisí krytí na míře zásahů centrální banky. Účetní přesun má protizápis v portfoliu a neovlivní vypočtený kurzový tlak. Vyžaduje celý uzavřený rok s kladným dovozem. Při vyšším finančním riziku, odlivu kapitálu či používání společné měny se neprovádí. Vlastní intervence členů měnových unií zůstávají vypnuté. Samostatnou rozvahu společné centrální banky tento model zatím nevede.

Zisky přeúčtované mezi zeměmi ovlivňují daňový základ a příjmový účet. Soukromá pohledávka má ve finančním účtu stejnou hodnotu s opačným znaménkem. Do příjmů dostupných pro nákup rezerv, kurzového tlaku, dovozního rozpočtu a obnovitelného úvěru tato účetní částka nevstupuje. Případná hotovostní platba se musí zachytit samostatně.

## Měření

Soubor `trade-errors.csv` vzniká při každé historické kontrole. Pro dovoz, vývoz a rezervy uvádí počet dostupných pozorování, medián a 90. percentil absolutní relativní odchylky. Dále počítá hodnoty pod čtvrtinou a nad dvojnásobkem historického údaje. Přesná hranice se do počtu nezahrnuje. Chybějící údaje a nekladné základy se při výpočtu relativní chyby vynechávají. U krytí dovozu dělíme zásobu rezerv na konci roku průměrným měsíčním dovozem za stejný rok.

## Výsledky

Historický běh se semenem 2000 splnil původní kontroly zemí pro rok 2004 a všechny roční limity do roku 2025. [Porovnání po letech](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/world-trade-comparison.csv) uvádí počet zemí a výsledky před změnami i po nich. Změny objemu obchodních příležitostí a správy přebytečných rezerv nabíhají po úvodním pětiletí, proto hodnotíme roky 2006–2025 i samostatně.

| Ukazatel | Průměr ročních mediánů před | Po | Let se zlepšením z 20 | Průměr ročních 90. percentilů před | Po |
| --- | ---: | ---: | ---: | ---: | ---: |
| Dovoz | 32,78 % | 31,11 % | 17 | 72,79 % | 71,48 % |
| Vývoz | 41,28 % | 38,23 % | 20 | 81,94 % | 79,25 % |
| Rezervy | 62,53 % | 60,66 % | 15 | 117,79 % | 108,15 % |

Počet dvojic země a roku s rezervami nad dvojnásobkem historické hodnoty se snížil z 377 na 326 z celkových 3 329 pozorování. Pod čtvrtinou hodnoty zůstalo 750 případů oproti původním 774. U dovozu se přes lepší medián zvýšil počet případů nad dvojnásobkem z 93 na 109 z celkových 3 276 pozorování.

| Rok 2025 | Počet zemí | Původní medián chyby | Nový medián chyby |
| --- | ---: | ---: | ---: |
| Dovoz | 134 | 39,13 % | 33,99 % |
| Vývoz | 134 | 45,49 % | 39,36 % |
| Rezervy | 128 | 67,36 % | 62,91 % |

### Příklady a omezení

- V roce 2024 zůstal medián chyby rezerv na 64,38 %. Přitom 90. percentil klesl ze 119,07 % na 97,37 %. Česko si v upraveném běhu zachovalo vlastní měnu a krytí dovozu vzrostlo z 0,45 na 5,56 měsíce. Historický poměr byl 7,84 měsíce. Chyba českého vývozu ale vzrostla z 19,06 % na 26,06 %.
- U USA klesla chyba rezerv v roce 2024 ze 196,39 % na 56,99 %, v Ugandě ze 7,01 % na 5,00 %. U Číny naopak vzrostla z 53,95 % na 62,60 %. U Palau pro tento rok nemáme srovnatelnou hodnotu rezerv.
- Na Bahamách se zásoba rezerv v roce 2004 změnila z 11 168 na 132 milionů USD při historické hodnotě 674 milionů. Účetní oprava odstranila velké nadhodnocení, ale podhodnocení je stále významné.
- V roce 2025 vzrostla chyba počtu obyvatel z 5,74 % na 5,75 % a výroby elektřiny z 20,37 % na 20,48 %. Všechny roční populační bilance se uzavřely.

## Kontrolní běh

Jiná posloupnost událostí se semenem 42 ověřuje citlivost na náhodu ve stejném historickém období. V letech 2006–2025 klesl průměr ročních mediánů chyby dovozu z 32,01 % na 30,71 %, vývozu z 39,60 % na 36,68 % a rezerv z 61,83 % na 59,38 %. U rezerv se výsledek zlepšil v 16 z 20 let. V samotném roce 2025 stoupl medián z 67,47 % na 68,13 %, zatímco 90. percentil klesl ze 109,10 % na 97,38 %. U dovozu přesáhl model dvojnásobek historické hodnoty ve 110 případech proti původním 93. Jde o opakující se slabinu. Obě srovnání hodnotí období s dostupnými historickými řadami. Vývoj po roce 2025 tím není ověřen.

## Reprodukce

Z kořene repozitáře lze spustit tyto příkazy. Historické limity se kontrolují pro hlavní běh se semenem 2000.

```sh
dotnet build src/WorldSim.Cli -c Release
python scripts/test-world-validation.py
python scripts/test-world-ensemble.py
python scripts/world-validation.py --years 5 --out .local/trade-short --baseline docs/calibration/world-baseline-2004.csv
python scripts/world-validation.py --years 26 --out .local/trade-main --baseline docs/calibration/world-results-2025.csv
python scripts/world-validation.py --years 26 --seed 42 --out .local/trade-check
```
