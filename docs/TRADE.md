# Světový obchod

V detailu země otevři **Ekonomika → Světový obchod**. První výkaz vznikne po uzavření ledna. Mapa ukazuje vazby podle hodnoty zboží a služeb. Křivky spojují obchodní partnery, přesnou trasu lodi z nich vyčíst nelze. V záložce Závislost ukazuje barva podíl největšího dodavatele. Žebříček porovnává země pro zvolený výrobek. Regionální rozdělení a důvody nevyřízených objednávek se vztahují na celý koš.

V **Kanceláři vlády → Program** může výkonná moc za jeden bod politického kapitálu změnit obchodní politiku. Přijetí pokynu nevyžaduje další potvrzení v každém měsíci. Pokyn platí po dobu funkčního období a mandátu. Zvolené opatření nahrazuje předchozí opatření. Cíl zásob a priorita se vztahují k vybranému trhu. Limit na dodavatele je podíl celého schváleného dovozního rozpočtu. Čerpá se z něj i clo a dopravné za všechny trasy k danému partnerovi. Jeho snížení může nechat část objednávek bez dodavatele. Při nulovém cíli zásob se nouzový zákaz vývozu neaktivuje. Služby se neskladují.

## Výchozí pozorování

Zdrojem je [CEPII BACI, HS96, vydání 202601](https://www.cepii.fr/CEPII/en/bdd_modele/bdd_modele_item.asp?id=37), rok 2000. Metodu popisují Guillaume Gaulier a Soledad Zignago v práci *BACI: International Trade Database at the Product-Level. The 1994–2007 Version*, CEPII Working Paper 2010-23. [Archiv HS96](https://www.cepii.fr/DATA_DOWNLOAD/baci/data/BACI_HS96_V202601.zip) obsahuje oba vstupy pro převod.

```sh
python3 scripts/trade-opening.py BACI_HS96_Y2000_V202601.csv country_codes_V202601.csv
```

SHA-256 ročního CSV je `4c7ae164c7d38c7f6beeeadd327f09f541706a41ffa336f11630313968df0461`. Kontrolní součet souboru kódů je `c6892f28bea23d689b29b074d299cea7f5196c708b03026fbe419fa4ecb4e820`.

Celkem 21 956 řádků zachycuje dvojice zemí a 364 řádků shrnuje zbytek světa pro národní strukturu. Údaje jsou v tisících tehdejších USD, zaokrouhlené po agregaci. Řádka může mít nulové hodnoty po zaokrouhlení nebo jen odděleně účtované komodity. BACI nerozlišuje všechny správy v mapě. Kód 490 zastupuje Tchaj-wan, Srbsko a Černá Hora odpovídají výchozí unii. Kosovo, Lichtenštejnsko, Monako, Západní Sahara a Vatikán nemají vlastní pozorování. Používají neutrální skladbu uvnitř skupin a dostupné ekonomické a regionální vstupy. Stejnou cestou vzniká výchozí profil nové země.

Čtyři překrývající se kapitoly HS 84, 85, 72 a 87 slouží jen ke složení celního koše. Přímé průmyslové účty a měsíční koše konkrétních tras mají přednost. Potraviny, energetika, strategické suroviny a zbrojní zakázky používají samostatné mechanismy. Pozorované roční hodnoty určují váhy a specializaci. Peníze vzniklé fakturací se započtou do dosavadních účtů zahraničního obchodu přesně jednou. Národní výchozí objemy nadále určuje `commerce-2000.json` po odečtení samostatně vypořádávaných toků.

Vliv vstupu do WTO na nové zakázky nabíhá 36 měsíců od přijetí ve hře. Členství při spuštění už zahrnují výchozí podíly. Po vystoupení, pozastavení členství nebo zániku vlády se výhoda neuplatní. Model využije nejvýše trojnásobek roční míry investic do stropu 100 %, sníží jej o izolaci a vydělí jedničkou zvýšenou o podíl výchozího obchodu na produkci. Stát s velkým objemem obchodu už má více dodavatelů a menší prostor pro expanzi. Při navazování dalších dovozních vztahů zpomaluje počáteční tempo také výchozí celní zatížení, s největším účinkem od 20 %. Náklady a skutečná dostupnost dodávek se nadále ověřují u každé objednávky.

## Pořadí vypořádání

Při výběru obchodních partnerů se porovnávají objednávky v penězích. Každý odběratel si ponechá 24 hlavních nabídek a každý dodavatel 12 největších dostupných poptávek. Další místa se střídají i po přelomu roku. Volná kapacita dodavatele sama o sobě nezvyšuje poptávku. Pokud se při omezení seznamu ztratila část poptávky, dodavatel smí znovu oslovit zbývající zájemce. Rozsah druhé nabídky určuje geometrický průměr původní poptávky a kapacity, nejvýš do velikosti kapacity. Pokud se dodavatel nedostal mezi hlavní volby žádného zákazníka a zbývající objednávky nedosahují ani jeho kapacity dělené počtem zemí, nabídne jim celou kapacitu. Původní rozpočet i potřeby odběratelů dál platí.

Při porovnání dodavatelů se uplatní skutečná sazba dopravy a cla na hodnotu zboží v poslední faktuře. Sazba se přepočte na podíl zboží v aktuální poptávce, aby prodejce služeb nezískal výhodu při prodeji strojů. Nové spojení bez předchozího zboží začíná s běžnými náklady odběratele. Kurzové riziko se vztahuje i na služby.

U přímé silnice i říční cesty rozhoduje, kolik provozu dovolí obě strany hranice. U přístavů se kontroluje také povolení k průjezdu v tranzitní zemi. Válka mezi státy na trase může uzavřít i pozemní přístup do přístavu.

Pro zásilky přes další stát se nejprve porovnají možné železniční spoje. Aby se vyplatil vlak, musí převézt přes 40 % hodnoty objednaného zboží. Při přetlaku má přednost kratší doba přepravy a při shodě menší zásilka. Zbytek místa se rozdělí v poměru k nepokryté části přijatých objednávek. Zamítnutá nabídka nezabere místo ve vlaku. Služby nevstupují do rezervace přepravní kapacity ani do vykázané hodnoty nákladu v tranzitu. Omezení v přístavu platí pro trasy, které jej potřebují. Zásilky po železnici závisí na kapacitě trati a průjezdu přes hranici.

Na hranici a do přístavu vstupuje jen ta část zásilky, kterou lze po započtení cla a dopravného skutečně zaplatit. Po naplnění vlaku lze při dalším kole objednávek využít pravidelný námořní spoj. Pro vnitrozemí musí být přístupný přístav i tranzit. Druhá cesta má vlastní cenu, dobu přepravy a kapacitní omezení. Tranzitní země obdrží podíl z dopravného jen za zboží, které přes ni skutečně prošlo. Měsíční faktura zaznamená obě trasy a celkové dopravné. Zápočet, pojištění, odložená platba a přenos dluhu proběhnou za dvojici států jen jednou.

Před běžnými objednávkami se vypořádá dohodnutý koš zboží a služeb za smluvní cenu. Nedostupnou položku smlouvy nelze vykázat jako dodanou nákupem jiného zboží. I pro smlouvy platí omezení výroby, plateb a dopravy. Nové nabídky pak soutěží za aktuální cenu na trhu.

Po prvním kole běžných objednávek mají odběratelé ještě tři příležitosti doplnit chybějící nákupy na okamžitém trhu. V každém kole se nejprve sejdou nabídky všech dodavatelů a objednávky všech zákazníků. Když několik zájemců soutěží o stejné zboží, dostanou poměrný díl. Odběratel pak rozdělí svou poptávku jen mezi zboží, které dodavatel ještě může nabídnout. Obdobně se rozdělí zbývající peníze, průchodnost hranic a prostor na lodích. Teprve potom se vystaví faktury. Limit jednoho dodavatele zahrnuje i dopravné a clo. Dotace na jednotku prodeje v jednom kole vychází z prostředků dostupných na celý zbývající objem nabídky.

Pokles zásoby průmyslových vstupů se domácím továrnám započítá teprve po odečtení vývozu ze skladu a ztrát. Starší zásoba pomůže pokrýt běžnou výrobu. Dovezený díl může nahradit i místní výroba nad obvyklou domácí spotřebu. Díl, který zůstal ve skladu, se do této náhrady nezapočte. K úpravě náhradních dílů z nové objednávky je třeba skutečná dodávka i faktura.

Nedostatek výrobních dílů snižuje vývozní kapacitu pro zboží. Vývoz služeb včetně poplatků za správu peněz zůstává vystaven výpadkům a platební neschopnosti v celé ekonomice. Výše spravovaných vkladů není tržbou poskytovatele.

Dlouhodobý vývoj náboru v regionu závisí na zakázkách jeho hlavního odvětví. Při nedostatku dílů se tlak na nábor odvíjí od podílu pracovních míst v průmyslu. Podíl průmyslu na výkonu regionu slouží jako náhradní odhad, jen když chybějí údaje o pracovní síle.

K dalšímu prodeji lze použít jen zahraniční zboží z počáteční zásoby. Na jedné zásilce se může podílet nejvýše 26 %. Každá část zásilky podléhá sazbě podle vlastního původu. Současný příjem z jiného státu nemění původ zásob, které už byly ve skladu.

Zákaz vývozu zboží neuzavírá automaticky povolené služby. Omezení pro jednotlivé kategorie se uplatní při vypořádání nabídky. Náhradní díly pro přestavbu musí mít skutečné krytí ve fakturách, doručených dílech a objednaném množství nad běžnou potřebu.

Zlevněný tarif pro kombinaci silniční a říční dopravy mezi sousedy vyžaduje splavnou cestu v obou státech. Trasa přes další stát by vyžadovala zvlášť dohodnutý tranzit. Pro tuto nabídku proto nestačí. Výpočet pracuje se zbývající průchodností úseků a volnou kapacitou překladišť po započtení již přepraveného nákladu. Zásilky v obou směrech se o kapacitu dělí. U nabídky za milion USD připadá na říční úsek až 200 tun. Využitelný podíl určí slevu z ceny přepravy do 21 %, kterou dále snižují počet úseků a plavebních komor. Samotná nabídka nevykazuje další tuny v dopravním účtu.

Nedostupnou dopravu sledujeme po výrobcích. Ze smluvních i dalších objednávek se u každého použije nejvyšší odmítnutá částka za jedno kolo, nejvýše však dosud nevyřízená hodnota objednávek tohoto výrobku. Náhradní nákup ji sníží. Nevydané peníze za služby přetížení dopravy nezvyšují. Všechny částky se počítají v milionech USD, zásilky a zásoby se vedou samostatně ve stálých cenách.

Výchozí objemy popisují hodnotu faktur. Při sestavení dovozního rozpočtu kupující počítá i s obvyklými náklady na dopravu a clo u fyzické části běžné objednávky (82 %). Dopravu odhaduje z výchozích podílů dodavatelů a vzdáleností. Bez známých podílů použije průměr nákladů na jednotlivé trasy. Pro clo použije vyšší z průmyslové sazby a souhrnného dovozního odvodu. Pokud má zaplacené faktury z minulého měsíce, připadá 60 % váhy odhadu na skutečný poměr dopravného a cla k hodnotě dovozu. Ten už zohledňuje i služby a celní úlevy. Do odhadu vstupuje nejvýše sazbou 35 %. Dodatečné objednávky, objížďky i nové přirážky už musí pokrýt z téhož rozpočtu. Rezerva na tyto náklady nezvyšuje požadované množství zboží. Následuje ověření dostupnosti úvěrů a deviz.

Schválená částka kupujícího kryje cenu nákupu včetně skutečné dopravy a cla. Při dodatečné objednávce se účtuje pouze nová zásilka. Tržba dodavatele a hodnota dovozu se vedou bez těchto poplatků. V přehledu objednávek `MatchedUsd` zahrnuje i dopravné a clo. Jen zbytek schválené částky může zůstat nevyužitý kvůli přepravě, omezením nebo chybějící nabídce.

| Oblast návrhu | Co se počítá |
| --- | --- |
| 1–8 | Směry, produktové profily, rozdělení průmyslové přidané hodnoty, zaměstnanosti a investic, regionální specializace, celní koše, cyklus poptávky a expozice vůči surovinám. Historická výhoda časem slábne. Nové trhy mohou vzniknout i bez pozorované vazby. |
| 41–42 | Váleční protivníci a uzavřené platební vztahy se vyřadí před párováním. Další kola používají zbývající prostředky a volnou kapacitu. |
| 9–20 | Patnáct skupin zboží a pět služeb. Cena reaguje na globální nabídku a poptávku i místní sklad, kvalitu, sezónu a kupní sílu. Přebytek tlumí výrobní kapacitu, nedostatek podporuje investice. Vstupy, spotřeba a investiční zboží mají samostatné rozpočty. |
| 21–30 | Faktury podle dodavatele, hlavní původ zásob, reexport, koncentrace, zpoždění při změně dodavatele, dohody, krátkodobé nabídky, domácí náhrady a specifické vstupy pro výrobní odvětví. Vývoz z cizích zásob může využít pouze již přijaté zboží z minulého měsíce. |
| 31–40 | Dostupnost koridorů, průplavů a přístavů, silniční, železniční, kombinovaná a říční doprava, cena přepravy, prázdné zpáteční cesty, zácpy, přesměrování, válečné zatížení a rozvoj uzlů. Poplatky za tranzit mají protistranu. |
| 61–70 | Rozdělení domácí nabídky mezi regiony, dostupnost dopravní infrastruktury, venkov, přesuny přebytků, skladová kapacita, marže, koncentrace, ztráty, neformální nabídka a narušení při změně územní správy. Místní ceny vstupují do kupní síly domácností. |
| 43–50 | Odvětvové sazby podle celního území a původu, kvóty, reakce na dotovaný vývoz, omezení technologií, odveta a ústup po dohodě. Clo na ostatní zboží se vybere při příští uzávěrce. |
| 51–60 | Měna faktury, kurz a kurzové riziko, zápočet protisměrných pohledávek, odložené platby, pojištění, prodlení a odpisy. Nedostatek deviz přesouvá poptávku k důležitým vstupům. Nesplácení omezuje budoucí obchod i možnosti dodavatele. |
| 71–75 | IT, finance, přeprava, pojištění a licence. Při výběru hrají roli mzdy zastoupené příjmovou úrovní, technologická úroveň, vzdělání, dostupné jazykové vazby, přeshraniční kontakty a rozšíření digitálních služeb. |
| 76–85 | Obchodní strategie, priorita, limit závislosti, partner pro dlouhodobý kontrakt, podpora výroby nebo vývozu, cílové rezervy a krizové omezení. Náklady čerpají veřejný rozpočet. Nedostatek, ceny a nevyužitá kapacita ovlivňují podporu vlády. |
| 86–95 | Samostatné okno, interaktivní směry a závislost, kritické zásoby, posledních 24 měsíčních bilancí, cenové vlivy, faktury, žebříčky, důvody ztracených objednávek a změna od poslední návštěvy. Poslední návštěva se ukládá lokálně pro danou větev a stát, archiv ji nemění. |
| 96–100 | Mezipaměť geografie podle složení mapy, omezený seznam nabídek, společná přeprava více položek, stávající vektorové škálování objednávek a kontroly reprodukovatelnosti a bilancí. |

### Jednotky a zjednodušení

Vzájemné faktury členů měnové unie od prvního společného měsíce používají stejnou měnu bez kurzového rizika. Riziko nesplacení se posuzuje odděleně. Při pozdějším přehrání staré faktury zůstane zachovaná původní měna i kurz.

Objemy zásob a dodávek se měří v milionech USD při základních cenách. Měsíční faktury používají miliony běžných USD. Vývozce eviduje prodej při odeslání. Kupující může využít jen doručenou část. Přesun z přepravy na sklad už druhou fakturu nevytvoří. Součet počáteční zásoby, výroby a příjmu musí odpovídat součtu vývozu, spotřeby, ztrát a konečné zásoby.

Při vzniku dalšího státu se zásoby a již zaplacené zásilky na cestě rozdělí podle podílu obyvatel u spotřebního zboží a podle podílu na produkci u meziproduktů a vybavení. Podíl je odhadem umístění zásob. Při dalším odtržení se dělí jen zůstatek. Starší faktury zůstanou v uzavřených účtech. Místní rozvoz zahrnuje i zásilky, které dorazily z předchozího měsíce.

Místní cenový index vychází ze skutečných faktur. Součet hodnoty místního zboží v základních cenách, zaplaceného dovozu, dopravy a cla se dělí součtem objemů místního a odeslaného dováženého zboží v základních cenách. Teprve potom se zohlední dostupnost zboží, záměna za jiné výrobky a minulá cena. Pokud se nic nedováželo, výchozí poměr je jedna.

U surovin, dřeva, dusíku a krmiva se při poklesu objednávky rozdělí odběr mezi dostupné smlouvy podle sjednaného množství. Jestliže mají dva dodavatelé smlouvy na 600 a 900 kg, z objednávky 200 kg jim připadne 80 a 120 kg před případným omezením dopravy a dodávek. Omezení prodejce sdílejí jeho kupující. Původní objem smlouvy zůstává pro příští období v platnosti.

Původ smíšené zásoby zastupuje hlavní dodavatel. U jedné faktury se ukazuje jeden zdroj reexportu. Přesná genealogie jednotlivých součástek se neukládá. Objednávka na delší období přednostně využívá podíl z minulého obchodu a sjednaný cenový index. Nezaručuje dodávku při nedostatku přepravní kapacity. Peněžní pohledávky jsou analytickou součástí finančních účtů. Zápočet ani pojištění nevytvářejí dodatečné devizové rezervy. Úvěrové krytí je souhrnné.

Při vnitrostátním rozvozu základní poptávka regionu odpovídá počtu přítomných obyvatel po stěhování a vysídlení. Velikost zásilek určuje současně použitelný přebytek a neuspokojená poptávka po zohlednění dopravní dostupnosti. Když nestačí nabídka, dostane každý odběratel stejný podíl své dostupné objednávky. Při převisu nabídky se obdobně krátí výdeje dodavatelů. Zdroje se přiřazují od nejbližších skladů, od největších zásilek po nejmenší. V detailu je uveden dodavatel největší části zásilky. Národní součet počítá pouze příjmy, aby se stejná zásilka nezapočítala dvakrát.

Ostatní zboží používá sdruženou kapacitu podle dopravní situace. Lodní prostor, kapacita překladišť a průchodnost hranic se čerpají podle objemu zboží ve stálých cenách. Zvýšení ceny zboží samo o sobě nezvětší náklad. Pronajatou železniční trasu navíc omezuje hodnota rezervovaná ve smlouvě. Dovozní rozpočet, smluvní dopravné a clo se účtují podle běžných cen. Zpožděná část měsíční zásilky se přijme při další uzávěrce. Místní rozvoz a skladování shrnují regionální toky všech výrobků. Výrobci, zaměstnanci a domácnosti se promítají do podpory vlády souhrnně. Podíly domácích vstupů, sezónní změny, dostupnost služeb, úvěrové podmínky a šíření cenových šoků jsou modelové parametry.

[Kalibrace a scénáře](calibration/trade-experiments.md)
