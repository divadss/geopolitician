# Zbrojní výroba ve World 2000

## Co hráč uvidí

V **Bezpečnosti** lze rozbalit **Výroba a dodávky**. Horní část rozlišuje výrobu v zemi, vývoz, převzetí do služby a dovoz za poslední měsíc. Pod ní jsou otevřené zakázky, měsíční vytížení provozů a posledních 60 dodávek. Graf převzetí pokrývá nejvýše 24 měsíců. Částka u linky vyjadřuje objem práce v milionech USD, čísla v historii představují kusy.

V **Kanceláři vlády** výběr techniky, počtu kusů a technologické úrovně určuje dostupného dodavatele a výši splátky. Na začátku světa ještě podniky nemají měsíční výkaz. Taková objednávka čeká na potvrzenou kapacitu. Posádka je rezervovaná od objednání a do služby s novou technikou nastoupí při převzetí.

## Měsíční uzávěrka

1. Vláda čerpá schválené investice. Splátky konkrétních nákupů a zakázky loděnic jsou oddělené od částky rozdělované obecným trhem. Podnik vykáže tržby, zaměstnanost a změny kapacity. Při vysokém vytížení může z vlastního kapitálu otevřít další závod v jiném regionu.
2. Každý provoz má obor, umístění a strop práce. Rozhodují průmyslová úroveň při založení světa, modernizace, pracovní síla, konverze a dostupnost vstupů. Okupovaný provoz původní vlastník nepoužije. Výrobní schopnosti se během hry mohou změnit.
3. Vládní zakázky, rozpracované série a nové autonomní objednávky čerpají kapacitu téže sítě. Státy vyhodnocují ztráty, dřívější dodávky, vyřazování, personál, politiku vlády a vedené války. Zakázky mohou vzniknout i za míru. Velikost série ovlivňuje dobu potřebnou k zaplacení a dokončení.
4. Domácí výroba spotřebuje vlastní kapacitu. Licenční výroba zaměstná domácí provoz a část hodnoty připadne zahraničnímu partnerovi. Přímý dovoz využije linku vývozce. U autonomních objednávek je hotová zásilka do další uzávěrky na cestě. U objednávky vlády je přeprava zahrnuta do splátkového kalendáře. Embargo může převzetí zablokovat.
5. Náhrada ztráty stejného typu sníží počet chybějících kusů. Zbytek posílí stav techniky. Jednotlivé technologické úrovně se uchovávají zvlášť. Opravy poškozených kusů dál provádějí dílny. Začátkem roku se podle stáří a dostupných počtů vyřazuje část výchozí výzbroje.
6. [Sedm kategorií konvenčních střel](CONVENTIONAL-MISSILES.md) má vlastní sklady. Zásoba bezpilotních prostředků se účtuje samostatně. Obnova závisí na financované výrobě a převzatých dodávkách. Spotřeba rozlišuje ztracené opakovaně použitelné stroje a jednorázové prostředky. Dostupnost vychází z rozvoje schopností dané země.

Model pracuje s typy a počty kusů. Stát má pro každou kategorii nejvýše jednu rozpracovanou autonomní sérii. Přeprava využívá čas a obchodní omezení, jednotlivé zásilky nemají vlastní trasu na mapě. Firmy a jejich specializace vycházejí z regionálních hospodářských dat a herních průmyslových ukazatelů.

## Strategický program

Vazby na surovinovou bilanci, odborné zázemí a mezinárodní dohled popisuje [jaderná energetika](NUCLEAR-ENERGY.md).

Politické vedení může ponechat rozhodování vládě, program rozvíjet, pozastavit nebo snižovat zásoby. Bez potřebného mandátu, prostředků a splnění smluvních podmínek stát program nerozvine. Nový držitel může vzniknout až po dlouhodobém financování. Zahraniční reakce ovlivňují obavy dalších vlád a dostupnost obchodních partnerů. Politické rozhodnutí o použití zůstává samostatné.

Program čerpá část existujících provozních výdajů. Náhrada staršího kusu současně zvyšuje výrobu i počet vyřazených kusů. Čistý přírůstek zvyšuje zásobu. Účet kontroluje rovnost počátečního stavu a výroby se součtem rezervy, vyřazených, ztracených a použitých kusů. Rezerva zahrnuje i uzavřené zásoby a kusy v přesunu.

## Opakování kalibrace

Z kořene repozitáře lze spustit oba běhy. První argument určuje semeno, druhý počet měsíců.

```sh
dotnet run --file scripts/armament-calibration.cs -c Release -- 2000 120 > /tmp/armament-2000.csv
dotnet run --file scripts/armament-calibration.cs -c Release -- 2047 120 > /tmp/armament-2047.csv
```

Skript postupuje po dnech v plném světě od 1. ledna 2000 včetně běžných událostí. Nepředepisuje konkrétní války ani zásahy hráčů. Každý měsíc kontroluje bilanci zahraničních plateb, objem výroby a zásilek na cestě, soulad příjemek, limity podniků, nezáporné stavy a účet jaderných zásob. Úspěšný běh potvrzuje vnitřní konzistenci. Přesná historická produkce jednotlivých továren z těchto kontrol nevyplývá.

## Původní kalibrace zbrojní výroby za roky 2000 až 2009

Tento běh předcházel rozdělení střel do sedmi kategorií. Tehdejší počítadlo zachycovalo pouze výrobu pro doplnění zásoby lodních úderů. [Nové výsledky a válečné zkoušky](CONVENTIONAL-MISSILES.md) zahrnují i obměnu stárnoucích zásob, obchod a soutěž o výrobní kapacitu.

Obě simulace začaly se 198 zeměmi. Poslední uzávěrka připadá na 1. ledna 2010. Počet států se během běhu mění podle vývoje světa. Výroba v tabulce počítá kusy pozemní, letecké a námořní techniky dohromady. Střely a drony se sledují zvlášť.

| Ukazatel | Semeno 2000 | Semeno 2047 |
| --- | ---: | ---: |
| Vyrobeno | 54 174 | 55 284 |
| Převzato | 54 169 | 55 265 |
| Z toho licenční výroba | 3 989 | 4 407 |
| Odesláno do zahraničí | 2 208 | 1 635 |
| Převzato ze zahraničí | 2 203 | 1 616 |
| Na cestě při poslední uzávěrce | 3 | 5 |
| Odepsáno během přepravy | 2 | 14 |
| Vyřazeno pro stáří | 74 900 | 75 087 |
| Vyrobené drony | 1 308 | 1 411 |
| Střely pro lodní údery ve starém modelu | 391 | 500 |
| Další závody otevřené z reinvestic | 271 | 277 |
| Zadané série na konci období | 446 | 434 |
| Z toho pozastavené | 49 | 94 |
| Obnovené kusy jaderného arzenálu | 1 168 | 894 |
| Jaderný arzenál celkem na konci období | 20 657 | 20 428 |

První průchod ukázal, že měsíční výkaz přepisoval záznamy o otevření závodů. Dále se zpřesnily oborové předpoklady výroby, evidence technologických úrovní, přiřazení náhrad podle typu a odpis nedoručených zásilek. Po úpravě klesl proti prvnímu průchodu počet vyrobených kusů u semene 2000 o 592 a u semene 2047 vzrostl o 436.

Všech 240 měsíčních kontrol prošlo. Rozdíl mezi vyrobenou a převzatou technikou odpovídá zásilkám na cestě a odpisům. Výroba byla v obou světech nižší než počet kusů vyřazených pro stáří. Například počet letadel klesl z přibližně 70 tisíc na necelých 65 tisíc. Výsledek závisí i na ztrátách a na rozpočtu jednotlivých zemí.

Z výchozích 24 881 jaderných hlavic se zásoba snížila především v největších arzenálech. V obou světech zůstalo osm držitelů. Možnost vzniku nového držitele, zákaz při platné smlouvě a přerušení při nedostatku financí ověřuje samostatný test se změněnými podmínkami ve dvou zemích. Dvě semena nestačí k určení četnosti této vzácné události.
