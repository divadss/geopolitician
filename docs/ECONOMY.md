# Ekonomika World 2000

Podrobnosti o dodavatelích, podnikových účtech, devizách, domácnostech, financích a válečné výrobě uvádí [měsíční vazby ekonomiky](ECONOMIC-LINKS.md).

Simulace obchoduje, rozhoduje o financování a upravuje sazby samostatně. Na kartě **Economy** lze po první uzávěrce sledovat výsledky země a po výběru regionu také místní bydlení. Údaje za leden jsou dostupné od 1. února. Archiv čte tehdejší zprávu. U starších uložených her se historie začne plnit po první nové uzávěrce.

Postup kalibrace všech 198 zemí včetně historických dat a výsledků popisuje [globální kontrola](calibration/global.md).

## Jak číst výsledky

- Toky odpovídají jednomu měsíci, stavy poslednímu dni období. Národní účty vedou částky v milionech místní měny. Zahraniční účty používají miliony USD. Reálný produkt se agreguje v počátečních kurzech. Odhad parity kupní síly vychází z výchozí kupní síly země.
- Graf zachycuje až 13 uzavřených měsíců. Příspěvky v procentních bodech dávají dohromady meziměsíční změnu reálného HDP. Poslední položka zahrnuje veřejný výstup, daně a rozdíl proti samostatně vyčísleným složkám. Jde o účetní rozklad. Z něj samotného nelze určit příčinu změny.
- Srovnání dvou tříměsíčních období začíná po šesti uzávěrkách. Recese vyžaduje dvě poklesová období za sebou. Meziroční tempo HDP, cen a reálné mzdy vyžaduje 13 pozorování. Hodnoty obsahují sezónní vlivy.
- Vstupy využívají stávající [evidenci rešerše](../data/research/PROGRESS.tsv) a scénář [World 2000](../data/scenarios/00-world.json). Nové členění, přenosové koeficienty i rozhodovací prahy jsou herní odhady. Přesnost historických dat se automaticky nepřenáší na tyto odhady.

## Srovnatelnost příjmů a dluhu

Kupní síla regionu se řídí disponibilním příjmem ve stálých cenách na přítomného obyvatele. Počet ekonomicky aktivních ovlivňuje souhrn příjmů, ale při dělení se započtou také děti a senioři. Používá se obyvatelstvo období před vypořádáním nové migrace.

Poměr dluhu k HDP používá domácí měnu a posledních dvanáct měsíčních výkonů. Na začátku nebo po změně hranic doplňuje chybějící měsíce výchozí objem. Znak ≈ v ekonomice a žebříčku označuje tento odhad. U federací se stavy dluhů i součty domácích produktů převedou kurzem k témuž dni.

Pro modelovou cizoměnovou jistinu používá hra jedinou měnu USD. U emitenta v USD se nepočítá kurzové přecenění. Při prvním přechodu do nové verze se použije dosavadní vykázaná cizoměnová část, u nového světa odhad z otevřenosti ekonomiky. Nové tržní půjčky se rozdělují podle otevřenosti, prostředky MMF vstupují u nedolarových zemí do dolarové části. Splátky se nejprve použijí na závazky vůči MMF, poté poměrně. Úrok přísluší počáteční jistině. Po vypořádání peněžních toků se zbývající pohledávka zahraničních věřitelů přecení závěrečným kurzem. Kurzový rozdíl ovlivní stav dluhu bez dopadu na příjem z nových půjček. Po zrušení fixace další období používá volnější pravidlo devizových intervencí.

Pouhá evidence společné hranice nepozastavuje jednání ani rozvojové programy. Pro spolupráci použijeme blokaci při válečném stavu, probíhající diplomatické krizi, aktivních sankcích nebo při tlaku v neukončeném sporu od 40 bodů. Během blokace program drží jistinu a pozastaví čerpání, úročení a splátkový kalendář. Po uvolnění pokračuje podle zbývající splatnosti. Práh je herní předpoklad.

## Obchod a výroba

Osm výchozích směrů průmyslového obchodu má ve hře označení **Opening route**. Síť vyhodnotí i vzdálené dodavatele a vybere až čtyři další pro každého odběratele. Ty označuje **Estimated route**. Cena, kurz, spolehlivost, doprava, vztahy a cla ovlivňují pořadí nabídek. Odběratel u odhadovaných tras ověřuje, zda prodejce může dodat objednané množství ze zásob po odečtení dříve rezervovaných zakázek. Podle dostupného podílu objednávky se skóre násobí hodnotou od 0,1 do 1. Objednané množství se při tomto porovnání nemění. Stávající smlouvy mají po šest měsíců přednost. Noví náhradní dodavatelé začínají s poloviční kapacitou. Konflikt nebo embargo může obchod zastavit. Dopravní přirážka vstupuje do výběru, samostatný dopravce za ni neinkasuje tržbu.

Objem osmi výchozích smluv se mění s geometrickým průměrem relativního výkonu obou partnerů v běžných USD. Odhadované smlouvy doplňují cílovou poptávku ve výši 3,5 až 5,5 % průmyslové produkce podle otevřenosti obchodu. Při zhoršení financování tento cíl klesá až o 22 %. Nejprve se rezervují doložené směry, zbývající prostor posuzují odběratelé od největších podle výchozího objemu. Pořadí odběratelů může zvýhodnit velké ekonomiky. U skutečných dodávek se nedostatkové zásoby rozdělují poměrně.

Objednávky se zapisují před rozdělením zásob, takže uskutečněné dodávky nesnižují vykázanou poptávku. Firma může prodat nejvýše 60 % zásob, cílová zásoba se odvozuje z 12 % předchozí měsíční výroby s dolní hranicí 6 % výchozí produkce. Odběratelé mají pro objednávky společný limit 15 % produkce. V rámci země se rozděluje vývoz podle nabídky jednotlivých regionů a dovoz podle poptávky. Vývozce odepisuje dodané jednotky ze skladu. Odběratel účtuje jejich hodnotu do mezispotřeby. U ekonomiky s nulovým evidovaným průmyslem odebírají vstupy služby, pro odhad poptávky se používá 5 % jejich výstupu. Celní výnos prochází rozpočtem. Pokrytí objednávek ovlivňuje produktivitu dalšího období.

Patnáct odvětví včetně textilního průmyslu rozděluje přidanou hodnotu zemědělství, energie, průmyslu a služeb. Váhy zohledňují například vzdělání, investice, turistiku a minulou poptávku. Každé odvětví vykazuje zaměstnanost, mzdy, kapitál, investice, zisk a tři velikostní skupiny podniků. Jde o agregované skupiny se vznikem a zánikem podniků. Desetinné zbytky vzniků a zániků přecházejí mezi měsíci. U odvětví bez evidované firmy jsou zaměstnanost a přidaná hodnota popsány jako samostatná nebo neformální činnost. Jde o odhad uvnitř již započtené výroby. Účetní výroba a omezení práce, zásob a energie zůstávají na úrovni základních sektorů.

Ropa, plyn, uhlí, železná ruda, měď, dřevo a průmyslové materiály mají vlastní cenové indexy. Nabídka, poptávka a zásoby jsou vyjádřeny v násobcích běžného měsíce. Indexy ovlivňují náklady energie a investic. Domácí index elektřiny vychází z pokrytí energetické potřeby. Jediný trh jídla používá skutečné součty sklizně, potřeby a zásob v herních jednotkách jídla.

### Cla a obchodní spory

Na kartě **Economy** ukazuje **Trade and suppliers → Sector tariffs** sazby konkrétního dodavatele, jeho slevu a cenu včetně vyměřeného cla. Přehled **Customs and trade disputes** uvádí výchozí sazby, rozhodnutí vlády, výběr cla a poslední kolo každého sporu. Jednotlivé kroky spojuje v kronice odkaz na předchozí rozhodnutí. Vlády rozhodují samostatně.

**Výchozí sazby.** [Katalog](../data/catalogs/tariffs-2000.json) používá poslední dostupné obchodem vážené sazby doložky nejvyšších výhod (MFN) z let 1995–2000. Podkladem jsou [průmyslové výrobky](https://data.worldbank.org/indicator/TM.TAX.MANF.WM.FN.ZS) a [primární produkty](https://data.worldbank.org/indicator/TM.TAX.TCOM.WM.FN.ZS) z WDI. [Rešerše](../data/research/inbox/m5-bilateral-trade/wdi-mfn-tariffs-1995-2000/packet.json) zachovává i vyřazenou hodnotu 534,76 % u primárních produktů Džibutska. U chybějících dat model odhaduje průmyslovou sazbu od 1,5 % do 17,5 % podle uzavřenosti obchodu a základ pro primární produkty o 15 % výše. Rozhraní uvádí rok nebo označení **Estimated**.

**Odvětví a dohody.** Průmyslová objednávka obsahuje 40 % strojů, 32 % elektroniky, 6 % kovů a 22 % vozidel. Násobky sazby 0,90, 0,75, 1,35 a 1,45 zachovávají vážený průměr před přirážkami. Energie používá 0,55násobek sazby primárních produktů a jediná souhrnná jednotka jídla 1,45násobek. Vstup do [Evropské unie](EU.md) i vystoupení mění celní režim od účinnosti rozhodnutí. Přesná odvětvová struktura, slevy a chování vlád jsou herní odhady.

| Uspořádání | Snížení průmyslového cla uvnitř skupiny | Snížení cla na primární produkty | Vnější sazba |
| --- | ---: | ---: | --- |
| Členové EU | 100 % | 100 % | společná podle EUU |
| Evropské dohody | 100 % do EU, 90 % z EU | 0 % | národní mimo EU |
| EU a Turecko | 100 % | 0 % | národní mimo EU |
| EU a bývalý člen s novou dohodou | 90 % | 0 % | národní mimo EU |
| Česko a Slovensko do přistoupení jedné země k EU | 100 % | 100 % | společná podle CZE |
| NAFTA | 92 % | 65 % | národní |
| EFTA a EHP | 100 % | 20 % | podle vlastní celní politiky |
| MERCOSUR | 90 % | 70 % | zjednodušeně národní |

**Dopad na obchod.** Po první uzávěrce lze při nižším clu i součtu cla a dopravy převést až 60 % původní objednávky k jiným průmyslovým dodavatelům. Nový odběr u každého může vyrůst až o 35 %. Dále platí limity zásob, dopravy a rozpočtu. Přehled vykazuje jen dodanou část přesunutých objednávek. Vývozce snižuje fakturu o 15 % vyměřeného průmyslového cla. Vývoz i dovoz se vykazují ve stejné snížené hodnotě. Domácí výrobci mohou v dalším měsíci získat část poptávky. Do cen se postupně promítá 60 % vybraného cla. U jídla a energie se clo počítá z hodnoty dodaného přeshraničního obchodu.

**Postup sporu.** V lednu a červenci mohou vlády základní sazby upravit až o jeden procentní bod. Návrh Komise v EU vyžaduje kvalifikovanou většinu vážených hlasů Rady. V ostatních celních uniích mají vlády stejnou váhu. Rozhodnutí zohledňují program vládních stran, podporu vlády, nezaměstnanost, obchodní bilanci, inflaci a nedostatek vstupů. Čtvrtletně může začít spor s dodavatelem alespoň 15 % průmyslového dovozu. Pravděpodobnost závisí také na vzájemné důvěře a obchodních dohodách. Stát nebo celní unie může vést nejvýše dva aktivní spory současně.

První přirážka činí 10 procentních bodů v jednom odvětví. Po třech měsících může druhá strana odpovědět v jiném odvětví. Přirážky se mohou po dalších kolech zvýšit až na 50 bodů na každé straně. Spor pokračuje i po zániku původní smlouvy. S délkou sporu roste ochota jednat. Po dohodě se přirážky snižují o 15 bodů za čtvrtletí až na nulu. Další spor mezi stejnými stranami je možný po roce.

#### Kontrola cel ve World 2000

Oba běhy příkazu `audit data/scenarios/00-world.json 9132 SEED` pokryly 198 zemí a 300 měsíčních uzávěrek. K 1. lednu 2025 prošly ekonomické a demografické kontroly obou běhů. Počty sporů zachycují celé období. Podíl přesměrovaných dodávek se vztahuje pouze k hodnotě průmyslového obchodu v prosinci 2024.

| Seed | Zahájené spory | Odvety | Ukončené spory | Otevřené na konci | Přesměrované dodávky |
| --- | ---: | ---: | ---: | ---: | ---: |
| 2000 | 250 | 123 | 239 | 11 | 1,22 % |
| 2001 | 252 | 137 | 245 | 7 | 1,17 % |

Tyto běhy ověřují fungování mechanismu. Četnost konfliktů zatím nemá nezávislou historickou kalibraci. Starší ekonomické přehledy níže vznikly před přidáním odvětvových cel.

### Zásoby a dostupnost jídla

První rok zachovává výchozí objemy sklizně a vliv počasí. V dalších letech používá World 2000 při sklizni poslední známou zásobu v měsících místní spotřeby. Pěstitelé mění rozsah pěstování o 0,8 % za každý měsíc rozdílu proti rezervě 2,75 měsíce. Běžná roční úprava je mezi −5 % a +1,5 %. Při zásobě pod jeden měsíc a nedostatečné místní sklizni lze přidat až dalších 7 % předchozího rozsahu. Celkem se pohybuje mezi 10 a 150 % výchozího rozsahu. Při načtení starší hry bez tohoto údaje začíná na 100 %. Výnos roste od výchozího roku o 1,25 % ročně po 30 let, v dalším třicetiletí o 0,6 % ročně a poté zůstává stejný. Tyto parametry jsou odhady.

Přednost mají aktuální objednávky na spotřebu. Při jejich vývozu dodavatel po odečtení současné domácí spotřeby chrání ještě 72 % předpokládané potřeby do další sklizně. Region s pokrytou spotřebou může potom nakoupit až polovinu měsíční potřeby do rezervy na nejvýše dva měsíce, nejdéle do příští sklizně. Dodavatel musí zachovat vlastní zásoby do sklizně a nemůže přeprodávat právě dovezené jídlo. Pro tyto nákupy slouží pouze zbývající kapacita přímých tras mimo již vypořádané terminály. Stále platí dopravní omezení. Nevyřízená žádost o doplnění zásob nezvyšuje měřený nedostatek jídla.

## Domácnosti, práce a bydlení

Pět stejně velkých příjmových skupin rozděluje příjem, daň, spotřebu, úspory a dluh domácností. Postupně utrácejí jen dostupné prostředky. Model zachovává část předchozího rozdělení a zohledňuje vzdělání, přerozdělování a nezaměstnanost mladých. Giniho koeficient porovnává pět skupin. Podíl pod hranicí 60 % prostředního příjmu se odhaduje interpolací mezi průměry skupin. Při přesunu do sousední skupiny si domácnosti nesou poměrnou část úspor. Dluhová služba a náklady na bydlení odhadují tlak na další spotřebu.

Model práce vyhodnocuje volná místa, rekvalifikace, migraci, nedostatek kvalifikace, dlouhodobou nezaměstnanost a možnosti dojíždění mezi regiony. Odhad věku odchodu do penze se při zadlužení pohybuje mezi 65 a 68 lety. Mění účast na trhu práce a základ pro výplatu penzí.

Ve World 2000 se počet obydlí odvozuje z bytové kapacity a [regionální velikosti domácností](DEVELOPMENT.md). Výstavba reaguje na investice, ceny a úvěry. Při nízké neobsazenosti a kladném migračním saldu počítáme do roku 2005 s možností přednostní bytové výstavby z dostupných investic. Volná kapacita omezuje přistěhování. Vysoká nájemní zátěž tlumí porodnost. Národní ceny a nájmy jsou vážené počtem bytů.

## Veřejné finance a banky

Podnikové a majetkové daně, odvody z těžby, cla a státní dividendy se vybírají z dostupného přebytku po dluhové službě od druhé uzávěrky. S výjimkou cel snižují zbytkovou část původně kalibrovaných odvodů ze mzdy. Skutečný výběr cla závisí na kapacitě správy, korupci a dostupných prostředcích. Nepodařený výběr se nezapočítává do příjmu státu. Spotřební daň je odhadovanou součástí daně z prodeje. Školství, zdravotnictví, správu a dotace vyčleňuje model ze stávající civilní spotřeby. Volbu priorit vlády popisuje [M5](M5.md).

Pro plánování výdajů a úvěrový limit slouží průměr předchozích dvanácti měsíců. Při startu chybějící údaje nahrazuje výchozí objem produkce. Na úhradu starých závazků lze po použití hotovosti vyčerpat nejvýše polovinu zbytku tržního limitu po odečtení účelových úvěrů a financování současného schodku. Čerpaná část se přičte k dluhu.

Při růstu reálného produktu se základ rozpočtu civilních služeb zvyšuje o 32 % relativního růstu proti výchozí úrovni, nejvýše o 128 %. Proměnná část transferů sleduje růst nominálního produktu. Dodatečná podpora reaguje na rozdíl mezi posledním saldem a cílem. Její strop se odvozuje ze 70 % příjmů rozpočtu a dosahuje nejvýše 17 % měsíčního produktu. Při prudkém výpadku příjmů se strop snižuje postupně. Nedoplatky nebo rating D vedou ke snižování podpory.

Referenční poměr dluhu k HDP váží ze tří čtvrtin výchozí poměr země a ze čtvrtiny hodnotu 60 %. Výsledek omezujeme na 20 až 95 % HDP. Při předpokládaném nominálním růstu o 4,5 % ročně odpovídá stabilnímu poměru schodek ve výši referenčního poměru krát 0,045 / 1,045. Při dluhu 60 % HDP tak vychází 2,58 % HDP. Finanční napětí snižuje prostor pro schodek. Za každý procentní bod zadlužení nad referencí se cílové saldo zvyšuje o 0,065 procentního bodu, pod referencí obdobně klesá. Cíl se pohybuje od schodku 3,5 % po přebytek 2,5 %. Skutečné saldo vychází z měsíčních příjmů a výdajů a může tyto meze překročit.

Krátký, střední a dlouhý dluh mají modelovou splatnost 1, 5 a 15 let. Pro výchozí kupon se do 6,5 % použije výchozí sazba země a z části nad 6,5 % se přenese 15 %. Například při počáteční sazbě 40 % se starý dluh úročí 11,525 %. Je to odhad podílu dluhu s proměnlivou sazbou. Při omezení přístupu k trhu se přeceňuje jen odpovídající část splatných dluhopisů. Při napětí mohou zahraniční a část domácích věřitelů odmítnout obnovit krátkodobé financování. Pokud na splátku nestačí volná hotovost ani dostupný úvěr, stát odloží nekrytou jistinu. Zůstává součástí dluhu a nevzniká nový příjem.

Hodnocení D vyžaduje tři po sobě jdoucí měsíce potíží. Každý měsíc se započítá při nedoplatcích s úhradou méně než 95 % splatných úroků nebo při vynuceném odkladu jistiny přesahujícím 3 % měsíčního produktu. Samotné nezaplacené faktury státu nestačí. Při restrukturalizaci se prodlouží splatnost části dluhu. Způsobilá vláda získá na rok podmíněnou úvěrovou linku MMF s omezením civilních výdajů. Pouze skutečně čerpaná část se úročí zvýhodněnou sazbou do 4 %. Při rozlišení výpadku dluhové služby od ostatních nedoplatků vycházíme z [metodiky BoC–BoE, poznámka 1](https://www.bankofcanada.ca/2024/07/staff-analytical-note-2024-19/). Databáze zahrnuje i další typy selhání a dřívější závazky. Počet zemí s ratingem D proto nelze přímo ztotožnit s počtem zemí v databázi. Parametry a doba prodlení jsou herní odhady.

Banky rozdělují existující úvěry mezi podniky, spotřebitelské půjčky a hypotéky. Podíl pojištěných vkladů brzdí jejich odliv. Zahraniční mezibankovní pohledávky a financování využívají část již vykázaných aktiv a zdrojů. Potíže protistrany a náklady hypoték se promítají do rizika nesplácení.

### Úvěrový cyklus

Růst objemu úvěrů a nově poskytované půjčky zvyšují zranitelnost. Její světový průměr vážíme reálným produktem. Nad hodnotou 0,40 může dojít ke společnému omezení financování. Měsíční pravděpodobnost roste lineárně až na 1,8 % při hodnotě 0,72. Lokální výpadky závisí na nesplácených úvěrech, zadlužení vlády a nedoplatcích. Náhodný výběr používá samostatnou posloupnost určenou semínkem hry. Po šoku zůstává pětina nahromaděné zranitelnosti.

Napětí partnerů se přenáší podle hodnoty uskutečněného vývozu a dovozu. Při uzávěrce se používá poslední známé napětí partnera, takže výsledek nezávisí na pořadí vyhodnocení států. V dalším období se mění úvěrové limity, investice, spotřeba a poptávka po dovozu. Při maximálním napětí se faktor poptávky snižuje o 0,055 a plánované investice o 16,5 %. Bez dalších otřesů a přenosu ze zahraničí klesá napětí každý měsíc o 10,5 %. Pravděpodobnosti a síla přenosu jsou odhady.

Zahraniční účet páruje vývoz a dovoz, příjmy, remitence a přímé investice. Portfoliový tok vyrovnává účet po intervenci. Prodeje deviz omezují dostupné rezervy. Při vyčerpání rezerv a pokračujícím tlaku se může rozpadnout pevný kurz. Měnové unie zachovávají společný cíl. Nezávislost centrální banky je odhad z institucionálních dat.

## Reprodukce auditu

Z kořene repozitáře s nainstalovaným SDK spusťte

```sh
dotnet build WorldSim.slnx -c Release
python3 scripts/economy-audit.py --years 50 --seeds 2000 2047
```

Skript postupuje po dnech a kontroluje měsíční uzávěrky. Vypíše JSON po 1, 5, 10, 25 a 50 letech. Kratší běh lze zvolit kterýmkoliv z těchto horizontů. Roční index porovnává posledních 12 měsíců s výchozím rokem. Za první rok musí být mezi 98 a 102 %. Integritní testy kontrolují mimo jiné HDP, dluh, úvěry, zahraniční účty a publikaci dat. U každého dodavatele musí platit, že dodávka nepřesáhne objednávku. Součet potvrzených faktur se porovnává s vývozem i dovozem jednotlivých regionů v kurzech použitých k vyrovnání. Stavový počet zemí s ratingem D platí k datu uzávěrky. Pole `annualDefaultEntries` počítá vstupy do D za posledních dvanáct měsíců, včetně případných opakování.

### Historické srovnání

Pro srovnání používá pouze audit [50 hodnot WDI za roky 2000–2024](../data/research/inbox/m5-real-economy/wdi-world-gdp-and-merchandise-2000-2024/packet.json). Koeficienty modelu jsou pevné. Simulace nemá přístup k těmto budoucím údajům.

- **HDP.** Z [meziročních temp Světové banky](https://api.worldbank.org/v2/country/WLD/indicator/NY.GDP.MKTP.KD.ZG?format=json&per_page=100) skládáme index reálného výstupu. Pro srovnání má každá řada včetně simulace základ 100 ve svém uzavřeném roce 2000. Přípustná relativní odchylka na kontrolních horizontech do roku 2024 je 8 %. Audit uvádí také průměrnou absolutní chybu meziročních temp a jejich směrodatnou odchylku v procentních bodech. Počet let s poklesem sleduje meziroční změnu celoročního HDP od roku 2001.
- **Průmyslové dodávky.** Ze [světového vývozu zboží](https://api.worldbank.org/v2/country/WLD/indicator/TX.VAL.MRCH.CD.WT?format=json&per_page=100) vybíráme odhad hodnoty HS 72, 84, 85 a 87. [WITS](../data/research/inbox/m5-bilateral-trade/wits-wto-global-product-mix-2000-2023/packet.json) poskytuje světové podíly strojů a elektroniky, kovů a dopravních prostředků za roky 2000, 2004, 2009, 2014, 2019 a 2023. Vždy platí poslední dostupná struktura, tedy pro rok 2024 ta z roku 2023. Zahrnujeme celou skupinu strojů a elektroniky, 23,82 % kovů a 90,73 % dopravy. Tyto dva poměry odhadujeme podle [čtyř směrů BACI](../data/research/inbox/m5-bilateral-trade) mezi USA a Kanadou a mezi Čínou a Japonskem v roce 2000.
- **Kontrola odhadu.** V roce 2000 vychází podíl sledovaných kapitol na 42,6 %. Širší skupiny železa, oceli, strojů a dopravních prostředků z tabulky IV.1 WTO dávají 43,8 %. Při předpokládaném využití 12 % koše jako průmyslových vstupů vychází odhad 331,52 miliardy USD za rok 2000. Kvůli nejistotě členění a využití zboží používáme pro dodávky toleranci 25 %.
- **Zadlužení.** [Údaje MMF](../data/research/inbox/m5-finance-events/imf-government-gross-debt-2000-2024/packet.json) sledují hrubý dluh sektoru vládních institucí vůči ročnímu HDP. Pro každý rok vybíráme dostupné shodné kódy států World 2000. Původní kalibrační běh v tabulce níže používal dluh státu vůči dvanáctinásobku aktuálního měsíčního HDP. Medián se proto může odchylovat i vlivem sezónnosti a různého pokrytí zemí. Audit jej uvádí bez pevné tolerance.
- **Jídlo.** Pole `annualUnmetFoodShare` dělí celkovou neuspokojenou poptávku součtem potřeb za rok. Část, pro kterou ve stejném regionu a měsíci zůstaly neprodané zásoby, uvádí `annualUnaffordableFoodShare` jako podíl na téže celkové potřebě. `foodStockMonths` vyjadřuje zásoby na konci roku v násobcích prosincové potřeby. Přesun zásob mezi regiony závisí na dostupných trasách.
- **Interpretace mezí.** Obě tolerance jsou zvolené pro zachycení výrazných odchylek při změnách kódu. Nemají význam statistických intervalů spolehlivosti. Po roce 2024 se kontrolují účetní a provozní podmínky bez porovnání s budoucím vývojem.

## Ověření 12. prosince 2026

Každá verze proběhla se semínky 2000 a 2047 od 1. ledna 2000 do 1. ledna 2050. Jeden běh zahrnuje 18 263 dní a 600 měsíčních uzávěrek. Zpětný výpočet předchozí verze s doplněnými měřítky reprodukoval původní hodnoty. Oba nové běhy prošly účetními kontrolami a splnily zvolené meze v kontrolovaných letech.

Tabulka uvádí uzavřený rok. Sloupce HDP mají základ 100 v roce 2000. Dodávky a jejich orientační odhad jsou roční částky v miliardách běžných USD.

| Semínko | Rok | Obyvatelstvo v mld. | HDP hry | HDP WDI | Dodávky | Odhad | Vstupy do D za rok | Země v D na konci roku |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 2000 | 2000 | 6,247 | 100,00 | 100,00 | 331,4 | 331,5 | 3 | 1 |
| 2000 | 2004 | 6,581 | 116,71 | 112,44 | 431,6 | 443,1 | 0 | 0 |
| 2000 | 2009 | 6,938 | 135,48 | 128,61 | 559,5 | 544,3 | 0 | 0 |
| 2000 | 2024 | 7,907 | 198,37 | 199,44 | 1099,4 | 1105,0 | 1 | 0 |
| 2000 | 2049 | 9,980 | 318,50 | — | 2355,8 | — | 3 | 0 |
| 2047 | 2000 | 6,247 | 100,00 | 100,00 | 334,0 | 331,5 | 3 | 1 |
| 2047 | 2004 | 6,581 | 116,09 | 112,44 | 409,1 | 443,1 | 0 | 0 |
| 2047 | 2009 | 6,938 | 137,15 | 128,61 | 569,4 | 544,3 | 1 | 1 |
| 2047 | 2024 | 7,913 | 201,56 | 199,44 | 1120,5 | 1105,0 | 1 | 1 |
| 2047 | 2049 | 9,985 | 339,59 | — | 2867,9 | — | 0 | 0 |

### Srovnání s předchozí kalibrací

V každé dvojici je první hodnota pro semínko 2000 a druhá pro 2047.

| Ukazatel | Před úpravou | Po úpravě |
| --- | ---: | ---: |
| Odchylka reálného HDP 2024 v % | 1,78 / 3,12 | -0,54 / 1,06 |
| Odchylka průmyslových dodávek 2024 v % | 1,47 / 2,17 | -0,51 / 1,40 |
| Průměrná absolutní chyba ročních temp HDP 2001–2024 v p. b. | 1,96 / 1,71 | 1,82 / 1,61 |
| Směrodatná odchylka růstu 2001–2024 v p. b. | 2,15 / 1,99 | 1,88 / 1,57 |
| Počet let s poklesem HDP 2001–2024 | 2 / 1 | 2 / 1 |
| Přechody do D v letech 2000–2023 | 37 / 35 | 32 / 27 |
| Přechody do D v letech 2000–2049 | 79 / 78 | 49 / 43 |
| Medián dluhu v % HDP v prosinci 2024 | 18,7 / 18,9 | 58,1 / 59,2 |
| Medián dluhu v % HDP v prosinci 2049 | 0,0 / 0,0 | 67,9 / 66,9 |
| Státy s dluhem nad 40 % HDP v prosinci 2049 | 22 / 21 | 146 / 145 |
| Státy bez dluhu v prosinci 2049 | 121 / 124 | 34 / 35 |
| Nepokrytá poptávka po jídle za rok 2024 v % | 7,11 / 7,15 | 1,51 / 1,51 |
| Nepokrytá poptávka po jídle za rok 2049 v % | 20,34 / 20,18 | 9,35 / 9,06 |
| Regiony s nedostatkem jídla v prosinci 2049 | 314 / 314 | 81 / 76 |
| Zásoby jídla v měsících spotřeby v prosinci 2049 | 68,1 / 67,8 | 8,6 / 8,6 |

### Medián dluhu v procentech HDP

| Rok | Země s údajem MMF | MMF | Hra před úpravou | Hra po úpravě |
| ---: | ---: | ---: | ---: | ---: |
| 2000 | 161 | 53,6 | 58,0 / 58,3 | 57,9 / 57,9 |
| 2004 | 178 | 47,8 | 47,8 / 47,9 | 51,5 / 52,0 |
| 2009 | 184 | 36,3 | 39,0 / 38,3 | 53,1 / 55,4 |
| 2024 | 184 | 54,3 | 18,7 / 18,9 | 58,1 / 59,2 |

### Interpretace a omezení

- **Dluh.** V roce 2024 je medián blíž odhadu MMF. V roce 2009 se naopak odchylka zvětšila na 16,8 až 19,1 procentního bodu. Model zachycuje postupné rozpočtové přizpůsobení. Nezachycuje všechny historické změny financování nebo oddlužení.
- **Nesplácení.** V letech 2000–2023 vychází 32 a 27 přechodů do D. Ze [širších mapových údajů BoC–BoE](../data/research/inbox/m5-finance-events/boc-boe-default-transitions-2000-2023/packet.json) vychází 155 případů přechodu z nulového do kladného evidovaného objemu nespláceného dluhu proti předchozímu roku. U každého území počítáme nejvýše jeden takový přechod za rok a vynecháváme dvojice s nečíselným údajem. BoC–BoE zahrnuje i menší výpadky a jiný soubor území. Ve hře se započítá každý nový vstup do D včetně opakování. Přesná četnost bankrotů zůstává neověřená.
- **Růst a obchod.** Ve světových datech HDP poklesl v letech 2009 a 2020. V prvním běhu klesl do roku 2024 v letech 2006 a 2022, ve druhém v roce 2016. Ve všech třech případech se další rok vrátil k růstu. Největší odchylka úrovně HDP na kontrolních horizontech dosáhla +6,64 % v roce 2009 a u dodávek −7,66 % v roce 2004. Obojí platí pro semínko 2047.
- **Jídlo a populace.** V období 2025–2049 klesl průměr ročních podílů neuspokojené poptávky z 11,13 % v obou bězích na přibližně 3,49 %. Nejhorší byl v obou nových bězích rok 2049. Z celkové poptávky připadlo jen přibližně 0,05 % na neuskutečněné nákupy při dostupné místní zásobě. Většina chybějícího jídla se tedy do místa spotřeby v daném měsíci nedostala. Regionální dostupnost ovlivňuje v modelu i porodnost a úmrtnost. K 1. lednu 2050 žilo v simulaci o přibližně 0,44 miliardy lidí více než v předchozí verzi. Tento rozdíl zahrnuje i další ekonomické změny.
- **Nejistota.** Oba běhy používají stejnou sadu koeficientů. Dvě semínka neposkytují dostatečný vzorek k odhadu pravděpodobnosti extrémů. Údaje po roce 2024 popisují průběh hry bez historického srovnání.

### Regionální skladování jídla

Na konci měsíce World 2000 odečte od počáteční zásoby uskutečněné nákupy, vývoz a poskytnutou pomoc. U zbytku nad dvanáctinásobkem místní měsíční poptávky připadá na ztráty při skladování odhadem 0,4 % přebytku měsíčně. Nová sklizeň, dovoz a přijatá pomoc tento měsíc neztrácejí hodnotu. Společný fyzický účet tak má na jedné straně počáteční zásobu, sklizeň, dovoz a přijatou pomoc. Druhou stranu tvoří spotřeba, vývoz, odeslaná pomoc, ztráty při skladování a konečný stav.

Cena ztracené zásoby v místních maloobchodních cenách je vyčíslena u regionu. Fyzický odpis zmenší zásobu bez další transakce v HDP. Jde o odhad nákladu v naturáliích bez konkrétního stáří jednotlivých dodávek. Jediná abstraktní jednotka jídla platí i pro přepravu a pomoc.

Pro odhad cenové nedostupnosti se neuspokojená poptávka porovnává se zásobou před odpisem. Zbytek je fyzický nedostatek. V panelu země jsou regiony seřazené podle podílu nepokryté poptávky v posledním uzavřeném měsíci. S parametrem `--food-report soubor.csv` u příkazu `audit-all` vznikne nový soubor s měsíční bilancí regionů, součtem průchodnosti příchozích spojů a místní cenou. Existující soubor se nepřepíše.

## Reakce na hospodářské změny ve World 2000

- Při počátečním růstu nad 2 % se dodatečný poptávkový vliv přirozeného přírůstku postupně tlumí až o polovinu. V prvních pěti letech mohou realizované investice přispět k dohánění produktivity. Po odečtení odhadované obnovy ve výši 12 % HDP a nákladů na růst populace se uplatní nejvýše 2,2 procentního bodu růstu ročně. Rozhoduje zbývající mezera produktivity, dosavadní růst, vzdělání, energie a vstupy.
- Měnová autorita měsíčně uzavírá 8 % rozdílu mezi aktuální a žádoucí sazbou. Ta vychází z inflačního cíle, neutrální reálné sazby 1,25 %, odchylky inflace od cíle a čtvrtletního růstu. Citlivost na inflaci roste s nezávislostí autority. Zůstává omezení sazeb i vazba měn po společném přechodu. Banka promítá do ceny nového úvěru změnu nákladů na vklady podle jejich podílu na financování. Rizikové přirážky se stanovují zvlášť.
- Při odchylce reálného kurzu mimo pásmo od 1/1,2 do 1,2 původní úrovně se korigují 4 % přesahu v logaritmickém měřítku měsíčně, nejvýše čtyři procentní body. Domácí ceny pocházejí z poslední uzávěrky. Dolarový koš zdražuje stejně jako u dovozních nákladů. Výpočet zachovává měnové vazby i okamžitý tlak na kurz.
- Vystavení úvěrovému riziku se určuje ze stavů dluhu a půjček vůči ročnímu nominálnímu HDP. Měsíční toky se dál vztahují k měsíčnímu produktu.
- Po běžných dodávkách jídla se sezónní zásoby doplní nejprve po souši a potom ze zbývající nabídky přes dostupné přístavy. Každý průchod využívá pouze zbytek kapacity tras, terminálů a lodní dopravy. Ve variantě bez cla se zbývající kapacita počítá z jejích vlastních dodávek.

Uvedené koeficienty jsou modelové odhady. [Srovnání s historickými řadami](calibration/celkova-kalibrace.md) hodnotí výsledky na úrovni jednotlivých zemí i světa.
