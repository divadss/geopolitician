# Dánsko a podobné ekonomiky ve World 2000

Změny používá běžný denní běh. Měsíční uzávěrka spojuje obchod, měnu, trh práce,
výrobu energie a veřejné služby. Rozhraní zobrazuje uzavřená období.

## Regiony a hospodářství

- [Eurostat, regionální HDP](https://ec.europa.eu/eurostat/databrowser/view/nama_10r_2gdp/default/table?lang=en)
  v milionech EUR dává relativní váhy pěti dánským a dvanácti nizozemským regionům
  za rok 2000. Pro jedenáct belgických regionů používáme jako náhradní podklad
  rok 2005. Jde o zpětné přiřazení ke zjednodušeným hranicím hry.
  Soubor [north-sea-2000.json](../../data/catalogs/north-sea-2000.json) uchovává
  kód NUTS a hodnotu před normalizací. Normalizace vynechává extra-regio.
  Samostatně vedená území včetně Grónska a Faerských ostrovů si ponechávají
  vlastní produkt. Hlavní město má 37,8 % produktu pěti dánských regionů.
  Odvětví a podíly průmyslu jsou odhady.
- Profily v [advanced-2000.json](../../data/catalogs/advanced-2000.json)
  pokrývají nově Dánsko, Švédsko, Norsko, Finsko, Island, Belgii, Nizozemsko,
  Irsko, Rakousko a Portugalsko. Část růstu už vzniká investicemi a produktivitou
  v simulaci. Odhad tohoto překryvu se odečte od výchozího trendu.
  Poptávka reaguje na poslední uzavřený hospodářský vývoj odběratelů vážený
  skutečnými prodeji. Výchozí vazby zahraničních investorů jsou zjednodušené.
  Pro příjmy ze zahraničí se používají existující platby v účtech národního důchodu.
- [ECB](https://www.ecb.europa.eu/press/pr/date/1998/html/pr981231_3.en.html)
  uvádí centrální paritu 7,46038 DKK za EUR a intervenční body 7,29252 a 7,62824.
  Koruna sleduje uzavřený kurz eura. Sazba reaguje na evropskou sazbu, tlak na kurz
  a odchylku od parity. Rychlost přenosu do úvěrů a objem intervence jsou odhady.
  Prodej deviz omezuje stav rezerv. Při měnové krizi může kurz přejít na plovoucí
  režim. Členové eurozóny neprovádějí samostatné kurzové intervence vůči dolaru.
- Severské mzdy zohledňují inflaci, růst a napětí na trhu práce. Kvalita a dostupnost
  služeb ovlivňuje výběr daní. Rozpočtový stres omezuje rekvalifikace a obsazování
  míst. Vnitřní dojíždění vyžaduje současný přebytek i nedostatek pracovníků.
  Zaměstnanost ovlivňuje také trh bydlení. Od července 2000 postupně roste význam
  spojení přes Øresund, před otevřením mostu funguje přívoz. Výše koeficientů
  dojíždění je modelová. Hranice nemění bydliště dojíždějících.
- [WDI, naděje dožití](https://data.worldbank.org/indicator/SP.DYN.LE00.IN)
  poskytuje výchozí hodnotu a průměrné roční změny pro období 2000–2004 a 2004–2010.
  Jde o kalibraci na sledované období. Nejde o nezávislou předpověď.
  Simulace zvlášť sleduje pojištění, kapacitu, kvalitu a poskytnutou péči.
  Předpokládané pokrytí je 99,5 %, v Irsku a Nizozemsku 96 %. Životní podmínky,
  výpadky zásobování a péče mohou změnit skutečný výsledek.

## Energetika a zásobování

Rozdělení zdrojů a spotřeby v [energy-network-2000.json](../../data/catalogs/energy-network-2000.json)
je odhad v mezích národních součtů. Západní a východní část Dánska vyrovnávají
svou vnitřní bilanci odděleně do září 2010. Grónsko a Faerské ostrovy zůstávají
izolované. Regionální váhy větru se mění s počasím, aniž by přidávaly energii
k národní výrobě. Elektrárny v soustavě reagují na vítr, zimu a dostupnost
vody v Norsku a Švédsku. Nádrže mohou přenést vodu mezi měsíci.

Severské obchody řadí nabídky podle ceny včetně dopravy a ztrát. Model
předpokládá ztrátu 1,8 % na další zemi tranzitu. Izolované spojení mezi Ruskem
a Norskem neslouží k průchozímu obchodu. Jde o měsíční aproximaci trhu.
Teplo z kombinované výroby může ušetřit až čtvrtinu plynu pro přímé užití.
Zásoby uhlí zohledňují průměrný roční provoz. Když sjednaná paliva nestačí,
náhradní výrobu limituje nevyužitá provozuschopná kapacita a zůstatek paliva
po obchodu. Čerpání snižuje zásoby plynu nebo ropných produktů.
Výchozí volná kapacita špičkových zdrojů je odhadnutá z výroby.

Potraviny zůstávají jednou komoditou. Podíl průběžné produkce činí v modelu
62 % v Dánsku a na Islandu, 46 % v dalších severských státech a 90 % ve
vybraných vzdálených územích. U doložené roční soběstačnosti v úvodním roce
jsou proti druhému započtení výpadku chráněny všechny měsíce s produkcí.
Později platí běžné události. Grónsko a Faerské ostrovy mají plánovanou zásobu
na čtyři měsíce a kapacitu přístavů i pro její obnovu. Námořní spojení může být přerušeno.

## Parlament a samosprávy

Ve Folketingu obsazuje pět modelových regionů 135 obvodních a 40 vyrovnávacích
mandátů. Vstup do přepočtu umožní 2 % hlasů, obvodní mandát nebo dosažení
volebního čísla ve dvou ze tří oblastí. Výchozí upravená Sainte-Laguëova metoda
používá první dělitel 1,4. O dalším přepočtu rozhoduje platný zákon, historická
změna z roku 2007 se v simulaci automaticky nepřebírá. Jde o aproximaci na herních hranicích.
Při účasti obou ostrovních území volí každé dva poslance z místních stran.
Dánsko, Norsko, Švédsko a Island připouštějí menšinovou vládu tolerovanou
parlamentem. Tolerance sama nezajistí souhlas s rozpočtem.

Grónsko a Faerské ostrovy mají samostatnou místní politiku, čtyřletý volební
cyklus, vlastní příjmy a příděl z již vyrovnaného rozpočtu. Dotace se nepřičítá
podruhé k výdajům země. Místní vláda ovlivňuje sazbu daně. Podpora autonomie
a soběstačnost vstupují do ústavního procesu. Výchozí cenové indexy 1,28 a 1,11,
váhy vyrovnání 2,4 a 1,5, podpora stran a daňové přirážky jsou modelové.
Při stěhování a turistice se na obě území automaticky nepřenášejí výhody členství
Dánska v EU. Samospráva se vztahuje pouze na území v rámci Dánska.

## Kontrola změn

Srovnání vychází ze scénáře `00-world.json` s denním krokem `Advance(world, true)`.
Před změnami i po nich má výchozí běh `EventSeed = 2000`. Druhý běh
používá `EventSeed = 2027`, začíná rovněž v roce 2000. Úprava modelu může
změnit splnění podmínek událostí i při stejném seedu.

[Výsledky 12 zemí](dansko-2004.csv) porovnávají rok 2004 s řadami
[WDI](https://databank.worldbank.org/source/world-development-indicators),
[OWID Energy](https://github.com/owid/energy-data/blob/master/owid-energy-data.csv)
a [denními kurzy ECB](https://www.ecb.europa.eu/stats/eurofxref/eurofxref-hist.zip).
Růst používá součet dvanácti měsíčních reálných produktů proti roku 2000.
Stav populace je z poloviny roku. Populace a běžný HDP království v tabulce
sčítají DNK, GRL a FRO. Ostatní reference se týkají Dánska bez obou ostrovních
území. Rozdíly ve vymezení omezují přesnost srovnání.

| Ukazatel pro rok 2004 | Před | Po | Historie |
|---|---:|---:|---:|
| Reálný růst od roku 2000 | 10,08 % | 5,17 % | 4,69 % |
| Počet obyvatel království v milionech | 5,5192 | 5,5194 | 5,5098 |
| Nezaměstnanost | 5,02 % | 4,93 % | 5,20 % |
| Naděje dožití v letech | 76,30 | 78,17 | 77,49 |
| DKK za EUR | 6,8776 | 7,4363 | 7,4399 |
| Devizové rezervy bez zlata v mld. USD | 30,98 | 41,64 | 39,08 |
| Výroba elektřiny v TWh | 32,92 | 42,86 | 40,24 |
| Z toho vítr v TWh | 6,10 | 6,35 | 6,59 |
| Čistý vývoz elektřiny v TWh | −5,35 | 2,97 | 2,87 |
| Nominální HDP království v mld. USD | 197,19 | 173,95 | 255,53 |
| Mandáty ve Folketingu | 175 | 179 | 179 |

V období 2000–2004 počet měsíčních uzávěrek mimo pásmo koruny klesl ze 44 na nulu.
Objem obchodů s elektřinou evidovaných z Dánska do Kazachstánu, Mongolska a Číny
klesl ze 404 GWh na nulu. Volby 20. listopadu 2001 rozdělily 135 obvodních,
40 vyrovnávacích a čtyři severoatlantické mandáty.

Průměrná absolutní chyba kumulativního růstu ve 12 zemích klesla z 3,70 na 2,20
procentního bodu. Při druhém seedu je 1,58 bodu. U dožití klesla chyba z 3,30 na
0,36 roku. U nezaměstnanosti zůstala po zaokrouhlení na 1,58 bodu.
Slabší místa zahrnují růst Islandu, nezaměstnanost Portugalska a výrobu elektřiny
v Norsku. Dánské HDP v běžných USD se historické hodnotě vzdálilo. Průměrný
kurz vyšel 7,93 DKK za USD proti 5,99. Při přepočtu do korun zůstává rozdíl
zhruba 10 % (1 380 proti přibližně 1 531 mld. DKK). Samotná vazba na euro tedy
nevysvětluje celý rozdíl. Kurz eura vůči dolaru vzniká dál v simulaci.

[Desetiletá kontrola](dansko-2000-2009.csv) zahrnuje 120 uzávěrek na běh.
V obou bězích se koruna držela v pásmu a Grónsko i Faerské ostrovy pokryly
měsíční poptávku po potravinách. Nejvyšší roční podíl nepokryté poptávky
po elektřině v Dánsku činil 0,0041 %. Dva běhy nestačí k určení četnosti krizí.

Při seedu 2027 se ve hře v únoru 2009 oddělily Faerské ostrovy.
Ve výsledku posledních voleb se změna projevila až při volbách 20. listopadu 2009.
Zůstalo 175 dánských a dva grónské mandáty. Jde o vývoj simulace.
Hodnoty pokrytí spotřeby v souboru nadále sledují obě původní území
bez ohledu na státní příslušnost.
