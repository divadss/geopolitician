# Kalibrace říční dopravy

[Pravidla dopravy](../TRANSPORT.md#splavnost) shrnují provoz. Výchozí síť používá [katalog vodních cest](../../data/catalogs/waterways-2000.csv). V běžném světě rozhodují propojení, kapacity, místní hospodářství, počasí a aktuální kontrola území. Srovnávací tabulka z roku 2005 není součástí výpočtu hry.

## Jak číst katalog

Výchozí síť představuje 139 názvů, 152 pořadí stanic a 396 obousměrných spojů ve 411 regionech. Ve scénáři k 1. lednu 2000 jde o 69 správ. Soupis je pracovní rekonstrukce pro hru, nikoli úplný registr vodních cest. Polohy zastupují správní regiony. Názvy a identifikátory odpovídají herní geografii. Kapacity, přístavní kategorie a umístění překážek jsou rámcové odhady pro přelom tisíciletí. Drobná místní plavba může být sezónní a tvořit jen zlomek nákladu.

| Zápis | Význam |
| --- | --- |
| Druhý sloupec | Základní kapacita jednoho úseku v tisících tun měsíčně pro oba směry dohromady. |
| Třetí sloupec | Běžný, tropický, sezónní či chladný režim nebo průplav. Tropické i běžné řeky se řídí počasím v místě. |
| Mezery | Postupné propojení sousedních stanic. Společný klíč stanice spojuje různé řádky včetně soutoků. |
| Přípona za dvojtečkou | Oddělená stanice v témže regionu. Plavidlo přejde mezi dvěma stanicemi pouze přes uvedené spojení. |
| Hvězdička | Větší překladiště. Bez značky se předpokládá menší místní přístaviště. |
| Plus | Specializované překladiště hromadného nákladu s větší spádovou oblastí. |
| Vykřičník | Napojení na moře. Skutečné námořní úseky a přístup oceánských lodí nadále ověřuje námořní síť. |
| Stříška | Předchozí spoj překonává jez nebo zdymadlo. Komorami se počítá i průjezd po průplavu. |

Rozdělené větve zastupují například peřeje na Kongu, vodopády Khone na Mekongu, Asuánskou přehradu a přerušení vodní cesty u Itaipú. Překážky bez plavební komory nelze odstranit zvýšením skóre investicí. Model nerozlišuje jednotlivé lodě, průjezdné výšky ani měnící se ponor konkrétního plavidla.

## Podklady a postup

[Eurostat, Modal split of inland freight transport](https://ec.europa.eu/eurostat/api/dissemination/statistics/1.0/data/tran_hv_frmod?lang=EN&tra_mode=IWW) uvádí první společný rok 2005. Pro každou z 18 zemí s dostupným údajem se porovná poměr ročního výkonu na vnitrozemských vodních cestách k součtu výkonů silnic, železnic a vodních cest. Zahrnuty jsou i publikované nuly. Chybějící údaje a agregát EU se vynechávají. Každá země má stejnou váhu.

Všechny běhy začínají 1. ledna 2000 v běžném režimu. Každý zahrnuje 72 uzavřených měsíců. Hodnotí se měsíce 61 až 72. [Výsledky po zemích](waterways-2005.csv) uvádějí referenci, původní model v revizi `6c024cf`, nový model se stejným seedem 2000 a kontrolní běh se seedem 42. Srovnání ověřuje podíly dopravy. Nepotvrzuje absolutní tunáže jednotlivých přístavů ani světovou úplnost katalogu.

Z kořene repozitáře po instalaci .NET 11 lze opakovat výpočet a zkontrolovat chybu v procentních bodech.

```sh
mkdir -p .local
dotnet run --file scripts/waterway-calibration.cs -c Release -- 2000 72 > .local/water-2000.csv
dotnet run --file scripts/waterway-calibration.cs -c Release -- 42 72 > .local/water-42.csv
python3 scripts/waterway-score.py .local/water-2000.csv
python3 scripts/waterway-score.py .local/water-42.csv
```

## Rozdělení nákladu

- U průmyslového zboží odpovídá milion USD přibližně tisíci tunám. Mezi propojenými zeměmi lze na říční úsek přesunout až pětinu dodávky. U jídla se zachovává stávající jednotka hry. Přímé dodávky a cesty k přístavu mají přednost před pružnou místní poptávkou.
- Při výpočtu výkonu místní přepravy se délka jednoho úseku podle středů regionů omezuje na 65 až 550 km. Dálková průmyslová přeprava přidává 80 km na propojení. Jednotlivé regiony sdílejí výkon průjezdního úseku. Tranzit a překládku je třeba vyhodnocovat odděleně.
- Investice zvyšují místní překládkovou kapacitu a kapacitu navazujících úseků, maximálně do sta bodů. Poškození přebírá cyklus oprav z existující dopravní infrastruktury a přístavů.
- Přeprava vojska využívá schválené sousední úseky pozemního itineráře. Pro přepravu pěchoty se počítá s 0,35 t na osobu se zavazadly a vybavením, u mechanizovaných formací s 2,4 t. Zásobovací den představuje 40 kg na osobu. Překládka zabere půl dne a plavba urazí zhruba 220 km denně. Průchod stále podléhá pravidlům přístupu armád.

## Výsledky v plné simulaci

| Rok 2005 | Průměrná absolutní chyba v p. b. | Medián absolutní chyby v p. b. | Světový říční výkon v miliardách tkm |
| --- | ---: | ---: | ---: |
| Původní verze, seed 2000 | 8,747 | 5,308 | 150,50 |
| Regionální síť, seed 2000 | 3,605 | 2,265 | 246,72 |
| Regionální síť, seed 42 | 3,497 | 2,454 | 246,51 |

V prvním pokusu soustředění poptávky do vzdálených ústí omezilo i dopravu mezi sousedními přístavy. Oddělení místní a dálkové poptávky, poměrné rozdělení kapacity a navazující pozemní svoz snížily chybu roku 2005 na 6,553 bodu. Rozlišení velkých překladišť ji dále snížilo na 4,695 bodu. Poslední varianta zohledňuje velikost námořního uzlu a znevýhodňuje krátký svoz přes komory. Srovnávací panel posloužil při ladění. Druhý seed kontroluje citlivost na náhodné události, nejde o další nezávislý historický vzorek.

Největší odchylky při seedu 2000 zůstávají v Nizozemsku (29,11 % proti 43,2 %), Švýcarsku (9,83 % proti 0,1 %) a Rumunsku (14,55 % proti 23,2 %). Pro Česko podíl klesl z 8,74 % na 0,54 % při referenci 0,1 %. Země s krátkým úsekem na hranici jsou citlivé na rozúčtování přeshraničního výkonu. Ověření absolutních tunokilometrů po státech a místních překladištích zůstává otevřené.

Mimo evropský panel mají dva výsledné běhy například podíly 6,51 a 6,49 % v USA, 7,82 a 7,44 % v Číně, 1,33 a 2,37 % v Egyptě a 0,06 % v Papui Nové Guineji. Tyto hodnoty popisují chování modelu. V tomto srovnání pro ně nejsou zahrnuty národní historické reference.
