# Uzavřené ekonomiky ve World 2000

## Výchozí národní účty

[Rešeršní dávka KLDR](inbox/m3-opening-statistics/prk-national-accounts-2000/packet.json) obsahuje dva publikované odhady OSN pro rok 2000. HDP činí 22 807 milionů KPW a 10 607,907 milionu USD v běžných cenách. Při výchozích 23 665 910 obyvatelích vychází přibližně 448 USD na obyvatele. Poměr 2,15 KPW za USD slouží pro převod účtů. Kurz na neoficiálním trhu hra odhaduje zvlášť.

Přepočet v `scripts/prepare-world.mjs` zachovává relativní váhy regionů a podíl počátečního dluhu na HDP přibližně 64 %. Samotný podíl dluhu, index kupní síly 14, spokojenost 36 a z ní odvozená podpora 37,2 jsou herní odhady. Navazující rozpočty a úvěry musí používat stejnou měnovou základnu. Při načtení existující hry se historické účty zpětně nepřepočítávají.

## Kalibrační předpoklady

- [Profily 19 zemí](../catalogs/access-2000.json) doplňují dosavadní institucionální a diplomatické údaje. Hodnoty 0 až 100 přibližně vyjadřují míru jednotlivých omezení a podíly soukromého vlastnictví v roce 2000. Jde o předpoklady simulace. Cestovní povolení, hospodářská otevřenost, cenzura, příděly a plánování se mohou měnit samostatně.
- Zmíněné bilaterální restrikce vyjadřují výchozí omezení u konkrétních dvojic. Další změny vyplývají z diplomatických vztahů ve hře. Profil ekonomické zóny se vztahuje na celý herní region. Důvěryhodnost statistik, skrytá nespokojenost, neformální směna i paralelní kurz jsou modelové indexy. Programy stran a relativní vliv skupin jsou odhady.
- U KLDR počítáme se 2 % soukromého průmyslu a 5 % soukromých služeb. Pro chybějící údaje o roční spotřebě paliv používáme 10,5 TWh ropy, nulový plyn a 153 TWh uhlí. Výchozí těžba uhlí 167,155 TWh a výroba elektřiny 19,3 TWh zůstávají zachované.
- Při nastavení výživy jsme zohlednili dosavadní odhad produkce obilovin 2 942 000 tun. Celková spotřeba 7 099,773, sklizeň 5 443 a zásoba 3 500 jsou odhady v jednotné herní jednotce jídla. Hlavní sklizeň připadá na září. Pchjongjang má při rozdělení úvodních zásob váhu na obyvatele vyšší o 40 %. Součet zásob zůstává stejný. Pomoc odebírá zásoby dárci a zabírá část přepravní kapacity. Po obnovení dodávek zdravotní následky nedostatku postupně odeznívají.

## Ověření

V autonomním běhu World 2000 se seedem 2000 od ledna 2000 do konce prosince 2004 prošlo měsíční uzávěrkou všech 198 zemí. V prvním roce měla KLDR nominální HDP přibližně 448 USD na obyvatele, 1 796 příjezdů a 91 výjezdů v modelu cestovního ruchu. Jde o cesty, nikoliv počet osob. V červnu až srpnu chybělo postupně přibližně 10 %, 19 % a 22 % požadovaného jídla. Vedení země v tomto běhu zůstalo po pět let stejné. Tyto výsledky slouží ke kontrole chování modelu a nejsou historickou statistikou.

`AccessTests` prověřují první rok, měnu, vlastnictví, zásoby, pomoc, migraci a omezení cest. `PoliticsTests` kontrolují mimo jiné složení vlivových skupin. Další kalibrace potřebuje zejména nezávislé odhady zásob, reálných cest, přídělů, dluhu a měnových kurzů.
