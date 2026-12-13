# Energetika ve World 2000

V profilu země otevřete **Energetika**. Před první uzávěrkou je k dispozici výchozí roční mix. Poté přehled uvádí poslední dokončený měsíc. Výběr regionu doplní místní bilanci. V části **Obchod s energiemi a trasy** lze vybrat komoditu a zobrazit na mapě dovoz a vývoz. Šipky v seznamu ukazují směr vůči vybrané zemi. U LNG jde o odeslané zásilky. Výběr mění zobrazení, rozhodování vlád a provoz sítí probíhají automaticky.

Žebříčky obsahují výrobu a přeshraniční přenosy elektřiny, spotřebu na osobu, cenu, soběstačnost, náročnost na jednotku reálného produktu, podíl jádra a obnovitelných zdrojů, nedodanou elektřinu, těžbu tří paliv a energetickou chudobu. Nižší hodnota energetické náročnosti znamená úspornější výrobu. Údaje z výchozího roku se do uzavřených měsíců nezapočítávají. Starší uložené hry otevřou fyzické účty při další uzávěrce.

## Historické podklady

- [Our World in Data Energy Data](https://github.com/owid/energy-data) a [popis jednotlivých řad a jejich původu](https://github.com/owid/energy-data/blob/master/owid-energy-codebook.csv). Použit je pouze rok 2000. Zdrojový [CSV](https://raw.githubusercontent.com/owid/energy-data/master/owid-energy-data.csv) měl při zpracování SHA-256 `266f2e2baad7975351bc9bb4aa061d22b1da9fe4c47d51d2ac6071e01e171f76`. Obsah průběžně aktualizovaného zdroje se může změnit.
- [Pilot Eurostatu](../data/research/inbox/m5-energy-balances/pilot-eu-energy-balances-and-electricity-flows-1999-2001/packet.json) má pro Česko, Slovensko, Polsko, Německo, Švédsko a Norsko přednost pro hrubou výrobu elektřiny. Součet v GWh se převádí na TWh. Z obnovitelných zdrojů se odečte již započtená voda, vítr a slunce. Nerozlišený zbytek je připojen k ropě a ostatním zdrojům.
- Příkaz `python3 scripts/energy-opening.py cesta/k/owid-energy-data.csv` vytvoří [offline katalog](../data/catalogs/energy-2000.json). Šest zemí má výrobu z pilotu, 178 z OWID. Pro 14 dalších zemí včetně záznamů s nulovou poptávkou se odhaduje roční poptávka z obyvatel a příjmu na obyvatele. Odhad výroby počítá s vyšším dovozem v malých enklávách. Při chybějících řadách těžby nevzniká automaticky domácí těžba.
- U 120 zemí je rozdělení spotřeby paliv dopočteno z primární spotřeby, mixu a dostupné těžby. Minimální vstupy elektráren vycházejí z účinnosti 37 % pro uhlí, 45 % pro plyn a 34 % pro ropné produkty. Výchozí světový součet výroby v katalogu je 15 221,49 TWh.
- [Měsíční údaje UCTE a Nordelu](../data/research/inbox/m5-energy-balances) poskytují 168 hodnot přeshraničních toků ve 14 směrech a čtyři národní roční bilance za rok 2000. Metodiku a původ údajů popisují jednotlivé soubory `packet.json`. Viz také [ročenka UCTE](https://www.entsoe.eu/fileadmin/user_upload/_library/publications/ce/Statistical_Yearbook_2001.pdf).
- Příkaz `python3 scripts/energy-network.py` z těchto dávek a modelových parametrů obnoví [katalog sítě](../data/catalogs/energy-network-2000.json). Obsahuje 249 mezistátních spojení. Pro rok 2000 je v katalogu 124 elektrických propojení, 70 plynovodních a 24 ropovodních koridorů. Dále obsahuje 35 záznamů o kapacitě dovozu nebo vývozu LNG a odhady rafinérských kapacit pro 49 zemí. Přepočet počítá s 1,7 MWh na barel ropy. Jinde model odvozuje kapacitu z místní spotřeby a těžby.
- Trasy, kapacity, data zprovoznění, výchozí dodavatelské vazby, skladové zásoby a ceny jsou odhady. Katalog představuje výběr koridorů mezi zeměmi. Poloha spojnic na mapě je schematická. Přístavy bez vhodného záznamu v atlasu zastupují vybrané pobřežní regiony v `scripts/prepare-formation-network.mjs`.

## Pravidla modelu a odhady

1. U každého paliva se počáteční zásoba, produkce a dovoz rovnají spotřebě, vývozu a konečné zásobě. Těžbu omezují kapacita a zbytek ložiska po průzkumu. Členové modelové skupiny vývozců ropy mají cenově závislou kvótu a různou disciplínu. Do produktů přechází 92 % energie vstupní ropy. Spotřeba elektráren se započítá jen jednou.
2. Elektřina se obchoduje po nejvýše třech úsecích sítě, ropa a plyn po nejvýše šesti úsecích potrubí. Každý úsek má společnou kapacitu pro oba směry i pro tranzit. Uvnitř země omezuje kapacita regionální sítě příjem i odeslání elektřiny. Nevyužitelný přebytek se vykáže odděleně od ztrát. U vybraných ostrovů a oddělených území, například Francouzské Guyany, se místní výroba a spotřeba vyrovnávají samostatně. Pokrytí ostrovů je výběrové.
3. Měsíční toky z roku 2000 představují dodávky v různých hodinách, takže v jednom měsíci mohou proběhnout oběma směry. Dostupná výroba, síť a politické překážky je mohou omezit. Váha výchozího profilu klesá o deset procentních bodů ročně. U čtyř bilancí UCTE se základ spotřeby počítá z výroby a čistého dovozu. Korekce kvůli sezónnosti a vlastní spotřebě činí pro Polsko 0,938, Německo 0,9955, Česko 0,98 a Slovensko 0,987.
4. Při plném financování trvá výstavba vedení 24 měsíců, potrubí 36 měsíců. Na elektrárny, regionální síť a přeshraniční spoje lze využít nejvýše 35 % uskutečněných soukromých investic v regionu. Při částečné úhradě postupuje stavba pomaleji. U společného spoje rozhoduje nižší z podílů, které partneři dokážou zaplatit. Nové spojení může vzniknout podle katalogu, pokud oba státy zvládají průběžné náklady. Při využití alespoň 85 % roste počítadlo přetížení, jinak klesá. Při dosažení šesti měsíců mohou země zahájit rozšíření o 20 % původní kapacity.
5. LNG vyžaduje zkapalnění, průchozí přístavy a kapacitu pro zpětné zplynování. Při odeslání se účtuje vývoz a faktura, při další uzávěrce fyzický dovoz. Ostatní námořní dodávky paliv dorazí v rámci měsíce. Tanker může zásobovat vnitrozemí přes přístav třetí země a navazující ropovod. Pro vybrané náklady je možná také pozemní doprava.
6. Smlouvy na 24 měsíců se vyřizují před okamžitými objednávkami. Dodávka elektřiny podle historického profilu čerpá stávající smlouvu se sjednanou cenou a původním datem vypršení. U paliv je cílové minimum 65 % sjednaného objemu podle dostupnosti, přepravy a prostoru pro zásoby. Účtuje se jen dodaný nebo odeslaný objem. Výběr dodavatele zohledňuje cenu s dopravou, tranzitem a clem, zavedené vazby, vztahy a sankce. Při vysoké koncentraci se odběratel snaží nákupy rozložit. Závislost na dodávkách ovlivňuje diplomatický zájem o partnery.
7. Země při nedostatku čerpají zásoby. Cílová zásoba ropy odpovídá 26 až 81 dnům podle bohatství země. U plynu se zásoba doplňuje před topnou sezónou podle zeměpisné šířky a polokoule.
8. Pro každou technologii se vede skupina elektráren s reprezentativním regionem. Model zahrnuje údržbu, odstavování, čas výstavby, cenu paliv, technologické učení, finance a program vlády. Výroba, dovoz a vybití pokrývají dodávky, vývoz, ztráty, nabíjení a nevyužitou výrobu. Účinnost přečerpávání je 77 %, baterií 89 %. Poptávka závisí na příjmech, počtu obyvatel, průmyslu, sezóně, počasí a úsporách.
9. Místní velkoobchodní cena elektřiny vychází také z nákladů elektráren. Cena plynu zohledňuje místní nedostatek a předchozí ceny. Cenové indexy mají základ 1. Cenovou podporu nesou státní transfery. Nedodávky snižují využitelnou kapacitu a spokojenost.
10. Země platí fakturu v milionech USD. Dodavatel obdrží její hodnotu po odečtení tranzitu, každá tranzitní země svůj díl. Cla se vypočítají zvlášť. Ve World 2000 vycházejí zahraniční účty z těchto plateb. Původní regionální energetické jednotky nadále omezují chod výroby. Položka `EnergyValuation` vyrovnává rozdíl ocenění ve výdajové metodě HDP. Při rozdělení státu se zásoby a rozestavěné kapacity dělí podle podílu obyvatel.

V nabídce **Energetika → Obchod s energiemi a trasy** jsou nákupy, prodeje, příjem z tranzitu a saldo za poslední uzavřený měsíc. Volba **Využití sítě** ukazuje využitou i dostupnou kapacitu úseků, stav výstavby a rozšiřování. Časové řady uchovávají nejvýše 60 měsíců.

## Kontroly a kalibrace

`dotnet run --project src/WorldSim.Cli -c Release -- audit-all data/scenarios/00-world.json 366 2000` kontroluje první rok v běžné simulaci. Běh zahrnul 198 zemí a 3 470 regionů. Ve dvanácti měsíčních uzávěrkách činily faktury za elektřinu, ropu, plyn, uhlí a ropné produkty dohromady 595,41 miliardy USD. Rozdíl mezi nákupy a příjmy dodavatelů a tranzitních zemí byl v každém měsíci pod 0,01 USD.

| Ukazatel za rok 2000 v TWh | Před úpravou | Po úpravě | Bilance UCTE |
| --- | ---: | ---: | ---: |
| Čistý vývoz elektřiny Česka | 8,17 | 9,90 | 10,018 |
| Čistý vývoz elektřiny Slovenska | 2,74 | 2,36 | 2,673 |
| Čistý vývoz elektřiny Polska | −0,29 | 5,16 | 6,374 |
| Čistý vývoz elektřiny Německa | −0,03 | −2,50 | −3,154 |
| Nedodaná elektřina ve světě | 303,36 | 271,75 | — |
| Neuspokojená poptávka po plynu ve světě | 443,10 | 119,51 | — |
| Neuspokojená poptávka rafinerií po ropě ve světě | 152,85 | 0,00 | — |

Světová výroba elektřiny dosáhla 15 160,23 TWh. U plynu se 5 412,93 TWh vývozu rozdělilo na 5 286,38 TWh dovozu a 126,55 TWh LNG na cestě. Toky elektřiny z Česka na Slovensko a zpět vyšly na 4,266 a 1,272 TWh, z Německa do Polska a zpět na 2,004 a 0,689 TWh. Tyto hodnoty i národní bilance UCTE patří mezi kalibrační vstupy. Shoda na vybraných hranicích proto sama o sobě nedokládá historickou přesnost celého trhu. Zvláště v Brazílii zůstává vysoký modelový nedostatek elektřiny a v Belgii nedostatek plynu.

`EnergySystemTests` kontrolují účty, faktury, tranzit, společnou kapacitu úseků, přenos přes JSON, zásilky na cestě a rozdělení mezi nástupnické státy. Samostatný běh 600 měsíců ponechává výchozí obyvatelstvo a příjmy a průchozí přístavy. Ověřuje první rok výroby a hrubé toky na vybraných hranicích, rozšiřování sítě, spuštění nového spojení a dlouhodobou bilanci energetiky. Celá ekonomika se v tomto testu nevyvíjí.

## Plánování zdrojů a sítí

Model odhadne použitelný výkon zdrojů po údržbě a podle posledního podílu pokryté poptávky po palivu. U plynu musí existovat ložisko, plynovod nebo dovozní terminál. Dostupná přípojka sama nezaručuje dodávku. Při omezení výroby z fosilních paliv se počítá pouze očekávaný přebytek. Skutečná výroba se zúčtuje podle dodaného paliva. Po výpadku zůstávají objednávky otevřené, aby se dodávky mohly obnovit.

Po dvou celých letech model porovná dva poslední dvanáctiměsíční součty poptávky. Odhad růstu během výstavby omezí na 6 % ročně a tři roky. Rozestavěný výkon zahrne do plánu jen jednou. Pokud mezera trvá, může zvolit další dostupný druh zdroje. Uhrazená investice dál určuje postup stavby. Financování zohledňuje dluh vůči klouzavému ročnímu nominálnímu HDP.

Při vývozu na alespoň 98 % kapacity regionálního přenosu může dodavatelský region posílit síť, pokud se v zemi současně maří výroba a část odběru zůstává nepokrytá. Základ pro rozšíření omezuje místní přebytek i objem neuspokojené poptávky a zmařené elektřiny. Ostrovní regiony bez spojení zůstávají oddělené. Prahy a rychlosti jsou herní odhady.
