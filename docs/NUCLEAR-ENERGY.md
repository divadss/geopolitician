# Uran, jaderná energetika a strategické programy

Ve World 2000 sleduje hráč těžbu v přehledu **Strategické suroviny**, elektrárny a smlouvy v části **Energie → Jaderná energie a palivo** a stav strategického programu v přehledu zbrojního průmyslu. Přehledy se aktualizují po měsíční uzávěrce.

## Výchozí stav

[OECD NEA a MAAE, Uranium 2001](https://www.oecd.org/content/dam/oecd/en/publications/reports/2002/08/uranium-2001_g1gh2c35/uranium-2001-en.pdf) poskytuje dvě různé veličiny.

- Tabulka 9 uvádí těžbu 36 112 tun uranu v roce 2000 ve 21 zemích včetně malých objemů ze sanací a odhadů sekretariátu. Vstupy používáme jako výchozí roční objem. Skutečná těžba ve hře od prvního měsíce reaguje na podmínky dolů.
- Tabulka 2 uvádí k 1. lednu 2001 celkem 3 182 520 tun přiměřeně zajištěných zdrojů (RAR) v nákladové kategorii do 130 USD/kg. Součet zahrnuje i údaje v hornině před ztrátami při dobývání. U producentů s dostupným údajem přičítáme roční těžbu zpět. Změny průzkumu v průběhu roku 2000 neznáme. Čína, Maďarsko, Indie a Pákistán používají pro chybějící hodnotu původní modelový horizont 55 let. Objem RAR není zárukou budoucí rentabilní výroby.
- Ve 24 dalších státech evidujeme ložiska bez výchozí těžby. Zahájení vyžaduje investici nebo dostatečně vysokou cenu při příznivých provozních nákladech. Nová kapacita projde výstavbou. Rozdělení národních hodnot mezi hlavní revíry je aproximace. U sloučených mapových oblastí používáme reprezentativní region.

Soubor [nuclear-stations-2000.tsv](../data/catalogs/nuclear-stations-2000.tsv) sdružuje bloky do 195 elektráren ve 31 herních zemích. Historickou výrobu určuje [výchozí energetický mix](../data/catalogs/energy-2000.json). Rok a velikost v katalogu jsou reprezentativní hodnoty pro rozdělení národní výroby a stáří. Pro porovnání rozsahu slouží [MAAE, Country Nuclear Power Profiles, příloha II](https://www-pub.iaea.org/mtcd/publications/pdf/cnpp2003/cnpp_webpage/PDF/2000/Reports/ANNEXII.pdf). MAAE vykazuje i jednotlivé reaktory a jiné územní členění. Hra nepřehrává budoucí historické odstávky ani plánované dostavby. Starší uložené hry zachovávají existující účty dolů i souhrnnou kapacitu elektráren.

## Měsíční bilance

1. **Elektrárny** využívají provozuschopnou kapacitu a hotové palivo z počátku měsíce. Výchozí zásoba odpovídá šesti měsícům jmenovitého provozu. Při nedostatku se výkon mezi provozuschopné zdroje krátí poměrně. Fosilní záloha a přeshraniční přenos reagují na upravený výkon.
2. **Zpracování** přebírá primární surovinu odepsanou v minulé uzávěrce po odečtení samostatného strategického přídělu. K surovině z trhu se přičte jen skutečně uvolněná část dlouhodobých zásob. Obě dodávky se započítají jednou, v následující uzávěrce. Materiál čekající na zpracování zůstává odběrateli.
3. **Zahraniční dodavatelé** zpracují surovinu zákazníka a dodají hotové palivo. Zpracování doma i v zahraničí sdílí jeden limit na dodavatele. Kapacitu ovlivňují rozsah odvětví, odbornost, personál a finance. Pětileté kontrakty mají přednost před novými objednávkami. Válka, sankce, mezinárodní dohled a finance mohou omezit plnění. Při zásobě pod dva měsíce lze nevyhovující kontrakt znovu sjednat. Účtuje se jen cena skutečně provedené služby. Doprava paliva je souhrnná.
4. **Doplnění skladu** platí až pro další měsíc. Konečný sklad je počáteční zásoba plus vlastní výroba plus dovoz minus vývoz a spotřeba. Výroba na zakázku se tedy dodavateli současně odečte jako vývoz. Poptávka po nové surovině zohledňuje hotové palivo i objem čekající na zpracování.
5. **Nové kapacity** procházejí standardním investičním rozpočtem. Po alespoň roce provozních dat může i země bez jaderné energetiky při dostatečné velikosti sítě, ekonomickém zázemí, personálu, financování a nedostatku kapacity začít vlastní projekt. Dovozní závislost a energetická politika ovlivňují výběr. Výstavba vyžaduje 84 plně hrazených měsíců. Nová elektrárna nezíská bezplatné zásoby paliva.

## Dlouhodobé zásoby

Ročenka Uranium 2001 na straně 59 uvádí roční potřebu 64 014 t, těžbu 36 112 t a komerční zásoby na konci roku okolo 140 000 t. Z rozdílu 27 902 t přičítá model přibližně polovinu čerpání zásob a zbytek průběžným sekundárním dodávkám. Rozdělení je kalibrační předpoklad. Po započtení těchto průběžných dodávek odpovídá spotřeba přibližně 19,7 t na TWh. Surovinu na tento objem společně dodávají trh a dříve vytvořená zásoba.

Při inicializaci má trh vlastní provozní sklady a elektrárny již disponují hotovým palivem. Jako oddělená dlouhodobá rezerva se proto otevírá dalších 100 000 t rozdělených podle výchozí výroby. Každý měsíc lze uvolnit nejvýše 1/86 zbývající zásoby a 30 % aktuální potřeby. Při poklesu zásoby roste podíl běžné těžby a dovozu. Po rozdělení země se zásoba rozdělí spolu s elektrárnami. Nové zdroje ji nevytvářejí. Hra nepředepisuje konkrétní rok vyčerpání ani národní trajektorie.

## Životní cyklus a mimořádné události

Pravidelné odstávky jsou mezi elektrárnami rozložené v osmnáctiměsíčním cyklu. Ve stáří 54 let může dobře financovaný a personálně zajištěný provoz s malým poškozením projít placenou obnovou na dalších 12 let. Při vyřazení vzniká náklad na likvidaci. Obnova, likvidace i odstraňování škod vstupují do investičních požadavků, skutečné souhrnné platby omezuje rozpočet sítě.

Provozní riziko se vyhodnocuje jednou měsíčně pro každý aktivní areál. Plánovaná údržba, bezpečnostní odstávka, vyřazení a probíhající oprava včetně závěrečné kontroly tento los vylučují. Riziko roste se stářím, nedostatkem pracovníků a poškozením infrastruktury. Ovlivňuje ho také velikost areálu a bezpečnostní standardy odvozené mimo jiné z technologické generace a předchozí inspekce. Havárie vede k odstavení, nouzovému ubytování části místních obyvatel, poklesu regionálního výkonu a nákladům na obnovu. Počet lidí potřebujících ubytování je oddělený od skutečných přesunů. Denní evidence vysídlení zohledňuje již evakuované, kapacitu hostitelského regionu a možnosti návratu. Při rozdělení státu elektrárna zůstává v konkrétním regionu. Sklady a závazky se rozdělují podle převzatých kapacit.

## Bezpečnost civilních elektráren za války

Při měsíční uzávěrce se pro každý areál vyhodnotí místní boje, potvrzené dopady bojových akcí, okupace, dostupnost personálu a stav sítě. Elektrárna je chráněná civilní infrastruktura. Postup je stejný pro všechny země a nevyžaduje rozkaz hráče. Obsazení přeruší výrobu, vlastnictví elektrárny zůstává u dosavadního provozovatele. Válečné poškození má samostatnou evidenci. Bezpečnostní pásmo a ochrana infrastruktury snižují další riziko. Inspekce po uklidnění situace podpoří bezpečné obnovení provozu. Ověřená odpovědnost za ohrožení může zhoršit vztahy a na šest měsíců omezit vývoz služeb při zpracování paliva.

Lehké poškození znamená servisní odstávku. Další zásah během nedořešené vážné havárie prodlužuje sanaci v rámci téže události. Přechod k úplnému zničení má vlastní záznam. Vážná havárie vyžaduje sanaci a může způsobit únik. Zničená elektrárna se nevrátí do provozu a náklad na vyřazení se zaúčtuje jednou. Menší výroba vstoupí do běžného výpočtu toků elektřiny a odběru paliva. Historií posledních 32 záznamů lze listovat v detailu elektrárny.

Při zvládnuté havárii bez úniku je nouzové ubytování krátkodobé. Samotná oprava elektrárny může pokračovat déle. U rozsáhlejšího úniku se podle vývoje zatížení půdy postupně zmenšuje část území s omezeným návratem. Mimo tuto část se mohou obyvatelé po uklidnění situace vracet podle dopravní a ubytovací kapacity. Při souběhu s jaderným výbuchem dál platí jeho ochranná opatření.

Únik zasáhne místní region a slaběji přímo sousedící pozemní regiony, včetně zahraničních. Model používá herní indexy pro půdu, vodu, zdraví a omezený návrat obyvatel. Mají odlišná tempa obnovy. Každý region má jednu evidenci následků. Při souběhu s jaderným výbuchem se použije vyšší potřeba pomoci a vyšší kontaminace. Únik nezpůsobí další okamžité ztráty výbuchu. Vrstvu **Radioaktivní kontaminace** lze zapnout samostatně, přerušovaná hranice označuje omezený návrat do části území.

## Strategický program

Společným vstupem je dostupnost surovin, průmyslová kapacita a kvalifikace. Strategický odběr je abstraktní a má vlastní příděl v účtu materiálů. Hotové civilní palivo je vyhrazeno elektrárnám. Civilní elektrárna sama žádný vojenský program nespustí. Platí dosavadní podmínky pravomocí, platných smluv, politické podpory a rozpočtu. Délka i cena závisejí na schopnostech země. Nedostupný materiál nebo slabý průmysl mohou zastavit postup i omezit obnovu arzenálu.

S pokračujícím programem sílí zahraniční dohled. Vysoká úroveň spouští zprávu o přezkumu, ovlivňuje vnitropolitické náklady, obavy ostatních vlád ve sporech a ochotu zahraničních dodavatelů. Při pozastavení programu dohled postupně slábne. Podrobnosti o účtech jsou v [dokumentaci zbrojního průmyslu](ARMAMENTS.md).

[Kalibrace a postup ověření](calibration/nuclear-energy.md)
