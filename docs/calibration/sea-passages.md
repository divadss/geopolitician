# Námořní průjezdy ve World 2000

## Správa a námořní právo

V Kanceláři vlády je v oddílu **Diplomacie a obchod** dostupná správa průlivů a průplavů. Rozhodnutí podléhá pravomocem kabinetu. U každého spojení platí jeden provozní pokyn a samostatné nastavení mýtného. Návrat k automatické ochraně zachová sazbu. Pro obnovení základní sazby slouží hodnota 100 %. Pokyny se uplatní při měsíční uzávěrce, přežijí odhlášení a skončí s mandátem.

Geografická tabulka v `SeaPassages.Governance.cs` váže pravidla na pobřežní regiony. Správce provozního střediska průplavu vybírá mýtné. Při obsazení má přednost kontrolor, pak správce území a nakonec vlastník v aktuálním scénáři. Historické faktury bez uloženého správce zachovávají původní příjemce. U mezinárodního průlivu se vyhodnotí jednotlivé břehy. Jednostranná obecná uzávěra sdílených vod je částečná. Cílené zákazy jednotlivých správců se skládají. Platná tranzitní smlouva chrání mírový obchod před selektivním zákazem. Důsledky porušení úmluv se promítají do vztahů, přísněji u neutrálních průplavů.

Režim tureckých úžin zjednodušuje omezení válečných lodí válčících stran při námořním konfliktu s černomořským státem. Právní model nezachycuje všechny právní výjimky, návraty jednotlivých plavidel do domovských přístavů ani diplomatické notifikace. Příslušnost obchodního nákladu určují prodávající a kupující. Lodě nemají samostatný registr vlajek.

## Trasy a kapacita

Síť obsahuje 19 sledovaných průjezdů. Spojené úžiny Bospor a Dardanely tvoří jediný koridor. Lamanšský průliv sledujeme v nejužším místě u Doveru. Mimo kvóty zůstávají volná moře a delší cesty kolem mysů. Přístavy se řadí do mořských oblastí podle souřadnic. Přeprava mezi oblastmi vybírá cestu podle polohy, poplatků, pojistného a čekání. Kalkulace nabídek a strategických surovin používá stejnou síť s orientační dobou úseků. Jen fyzická rezervace nákladu čerpá přepravní kapacitu. Objednávka na moři se při uzavření úseku před lodí odkloní od aktuální pozice, případně čeká.

Přístavy a mýtné používají základ 10 mil. USD. Kapacita průjezdů se počítá po 20 tisících metrických tunách. Každá nová rezervace eviduje vlastní hmotnost. Při odklonu se účtuje pouze nově objednaná část cesty a při vyložení se hmotnost podruhé nepřičítá.

- U ropy, ropných produktů, LNG a uhlí vychází náklad z energie při nakládce. Model používá postupně 11,63, 11,9, 13,9 a 6,7 MWh na tunu. Při stejném objemu v TWh zdvojnásobení ceny nezmění hmotnost rezervovaného nákladu. Může ovšem změnit poptávku, poplatky nebo počet dostupných přístavních slotů. Průmyslové zboží a jednotná kategorie potravin mají stále orientační přepočty 13 a 28 tisíc tun na 10 mil. USD.
- U ropy a uhlí se podle vzdálenosti původních přístavů rozlišuje regionální a dálkový trh. Pro regionální službu nesmí základní námořní trasa překročit 6 500 km, což odpovídá přibližně deseti dnům plavby při rychlosti 14 až 15 uzlů. Tím se vyloučí například spojení Veracruzu s Long Beach, kde přímá spojnice vede po pevnině. Na regionálním trhu může menší loď s ponorem 9,1 m a šířkou 28 m převzít až 90 % objemu. U dálkových objednávek je možné naložit na lodě s ponorem 11,8 m a šířkou 32,2 m až 45 % ropy a 75 % uhlí. Zbytek potřebuje hlubší nebo širší cestu. Pro dálkový vývoz ropy od 8 500 km po moři se počítá s velkými tankery s ponorem 19,5 m a šířkou 60 m, pokud mezi oblastmi existuje alespoň jedna celoroční trasa pro takovou loď. Jinak zůstává standardní tanker s ponorem 14,5 m. Rozměry větší lodi vycházejí z [modelu VLCC 8 správy Suezského průplavu](https://www.suezcanal.gov.eg/English/Resources/Documents/Maritime%20Simulator/Full%20Brochure%20of%20the%20Navigational%20Simulator.pdf#page=17). Jde o předpoklady o skladbě loďstva. Při odklonu se zachovává skutečně naložený podíl menších plavidel. U průmyslových zásilek jsou na regionálních trasách dostupné menší nákladní lodě.
- Při výběru přístavu pro průmysl a paliva se porovnává poměr již využité či rezervované kapacity po započtení poloviny nové zakázky k provozní kapacitě. Tím lze rozdělit opakované objednávky mezi více pobřeží. Malá přístaviště a arktické terminály zůstávají záložní možností. Výběr alternativy respektuje fyzická omezení, válečná rizika a aktuálního správce. Západní pobřeží Honšú u Niigaty patří do Japonského moře.

Rozšíření průplavu zvyšuje kapacitu i mezní rozměry. Financuje ho čtvrtina mýtného z předchozího období. Provoz zdymadel čerpá zásobu vody, kterou ovlivňuje sucho a ztráty při katastrofách. Severní mořská cesta je sezónní. Rozšíření ani uzávěry se neplánují podle budoucích historických událostí.

Námořní hlídky, výsadky, zásobování a plánování dosahu dostávají stav průjezdů při uzávěrce. Vojenská síť pracuje s dosahem, případnou zastávkou a časem objížďky. Válečné lodě nespotřebovávají obchodní kvótu. Účinek blokád a jejich překonání vychází z bojů o přístupy, místní převahy, ochrany konvojů a mezinárodních misí. Poškození dopravní infrastruktury pobřežních regionů i miny přetrvávají a postupně se odstraňují. Cíl ovládnutí průjezdu lze zvolit pro probíhající bitvu o příslušný region. Štáb pak upřednostní jeho obsazení a námořní tlak v okolí.

## Kontrola

```sh
dotnet build src/WorldSim.Cli -c Release
for seed in 2000 8173 42
do
  dotnet run --no-build -c Release --project src/WorldSim.Cli -- trade-audit data/scenarios/00-world.json 12 "$seed" passages > "passages-$seed.csv"
done
python3 scripts/passage-calibration.py passages-2000.csv passages-8173.csv passages-42.csv
```

Každý řádek představuje jeden průjezd a uzavřený měsíc. Kontrola porovnává hmotnost rezervací s využitím každého průjezdu a součet mýtného se zásilkami. Ověřuje také dostupnou kapacitu a podíl na námořním obchodu každé země. Sloupec `tonnes` zahrnuje i paliva vykázaná zvlášť ve `fuelTonnes`. Roční skript vyžaduje 12 měsíců, každý průjezd právě jednou za měsíc a jedinečná semena. Bez historické reference nechává odchylku prázdnou. Jedna plavba může překročit více průlivů. Součet tonáže všech průjezdů tak může zahrnout stejný náklad vícekrát. Na mapě je u průjezdu dostupných 24 měsíců historie, nejvýznamnější aktuální objížďky a rozdělení podílů podle zemí.

## Historické srovnání

- [Suez Canal Authority, Navigation Report 2010](https://www.suezcanal.gov.eg/french/Downloads/DownloadsDocLibrary/Navigation%20Reports/Annual%20Reports%E2%80%8B%E2%80%8B%E2%80%8B/2010.pdf) a [American Shipper, duben 2006, tabulka 2](https://files.freightwaves.com/american-shipper/American-Shipper-Volume-48-Number-4-%28April-2006%29.pdf#page=72) uvádějí historické řady. Pro rok 2000 používáme referenci tržeb 1,94 mld. USD. Čistá lodní tonáž se liší od hmotnosti nákladu.
- [Panama Canal Authority](https://pancanal.com/en/first-quarter-statistics-reflect-continued-panama-canal-traffic-growth/) uvádí náklad v dlouhých tunách. [MarineLink](https://www.marinelink.com/news/panama-canal-income-up-3-1318473) uvádí za fiskální rok 2000 příjmy 574,2 mil. USD. Kalendářní rok simulace má jiné časové hranice.
- [EIA, World Oil Transit Chokepoints](https://www.eia.gov/international/analysis/special-topics/World_Oil_Transit_Chokepoints) slouží ke kontrole významu tras a možností objížďky. Tok ropy nelze ztotožnit s celým námořním obchodem.

Poplatky jsou efektivní sazby modelu. Kapacity, sezónní okno, technické limity, objem vody, pravděpodobnosti havárií a rychlost oprav jsou aproximace. Historická kontrola příjmů obou velkých průplavů nepředstavuje samostatnou validaci všech 19 kapacit a pravděpodobností.

### Kalibrace fyzických objemů v roce 2000

- [Statistická ročenka města Kiel, s. 192](https://kiel.de/de/kiel_zukunft/statistik_kieler_zahlen/_statistische_jahrbuecher/Statistischer_Bericht_Nr._257_-_Kieler_Zahlen_2017.pdf#page=192) uvádí 57 857 296 tun nákladu na Kielském průplavu. Před změnou měla simulace příliš málo regionálních plaveb a pro všechny zásilky ropy i uhlí používala jedinou příliš velkou loď.
- [MMF, zpráva 06/26, tabulka 9](https://www.imf.org/external/pubs/ft/scr/2006/cr0626.pdf#page=61) uvádí za fiskální rok končící 30. září 2000 náklad 193,7 milionu dlouhých tun. Násobení koeficientem 1,0160469088 dává 196,808 milionu metrických tun. Vedlejší údaj 229,9 představuje čistou lodní tonáž podle pravidel průplavu.
- Pro Korejský průliv není k dispozici srovnatelná roční řada. [Korea Shipping Gazette podle přístavní správy Ulsanu](https://shipschedule.co.kr/news/main_newsView.jsp?pNum=24968) uvádí za rok 2000 překládku 151,067 milionu tun v Ulsanu. [UNCTAD, tabulka 43](https://unctad.org/system/files/official-document/rmt2000_en.pdf#page=82) uvádí pro Pusan v roce 1999 přibližně 6,44 milionu TEU. Jde o kontrolu významu pobřeží. Ani jeden údaj se nepoužívá jako cíl průlivu. Přístavy obsluhují také místní plavby a část lodí může použít Cugarský průliv. Výchozí model soustředil téměř všechny korejské palivové a průmyslové objednávky v Inčchonu.
- [IEA, převody energetických jednotek](https://www.iea.org/data-and-statistics/data-tools/unit-converter) slouží jako podklad pro přepočty. Výhřevnosti jsou reprezentativní hodnoty. Podle [dobového přehledu s daty EIA](https://d231jw5ce53gcq.cloudfront.net/app/uploads/2017/05/RMI_Document_Repository_Public-Reprts_E01-04_FoolsGoldAnnot.pdf#page=28) prošlo v roce 2000 Hormuzem asi 15,6 milionu barelů ropy denně. Při zhruba 7,3 barelech na tunu přesáhla již samotná ropa původní roční limit 624 milionů tun. Provozní strop nyní odpovídá 960 milionům tun ročně před omezeními.

### Výsledky za leden až prosinec 2000

Tři plné běhy bez hráčských pokynů a umělých uzávěr poskytly 684 měsíčních záznamů. Tabulka uvádí miliony metrických tun rezervovaného nákladu. Výchozí měření používalo stejnou síť před opravou rozdělování zásilek, přepočtu paliv a velikostí lodí.

| Běh | Kiel | Odchylka | Panama | Odchylka | Korejský průliv |
| --- | ---: | ---: | ---: | ---: | ---: |
| Historické srovnání | 57,86 | | 196,81 | | — |
| Před kalibrací, 2000 | 4,28 | | 115,46 | | 0,38 |
| Před kalibrací, 8173 | 4,12 | | 125,45 | | 0,43 |
| Po kalibraci, 2000 | 58,69 | +1,4 % | 194,36 | −1,2 % | 133,75 |
| Po kalibraci, 8173 | 49,98 | −13,6 % | 194,89 | −1,0 % | 140,55 |
| Po kalibraci, 42 | 50,10 | −13,4 % | 182,82 | −7,1 % | 158,30 |

Při prodloužení mezní délky regionální trasy z 5 600 na 6 500 km klesla průměrná absolutní procentní odchylka na stejných třech semenech u Kielu z 15,6 % na 9,5 % a u Panamy z 3,6 % na 3,1 %. Zvolená varianta dává průměrně 52,92 milionu tun u Kielu, 190,69 u Panamy a 144,20 u Korejského průlivu. Všechny tři běhy sloužily k výběru parametrů. Ověření na dalších letech zůstává otevřené.

Tabulka uvádí mýtné v milionech USD před financováním staveb a počet měsíců s vyčerpanou kapacitou podle měsíčního výkazu.

| Semeno | Panama | Odchylka | Plné měsíce | Suez | Odchylka | Plné měsíce |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 2000 | 554,29 | −3,5 % | 2 | 1898,72 | −2,1 % | 5 |
| 8173 | 552,20 | −3,8 % | 0 | 2027,54 | +4,5 % | 7 |
| 42 | 506,51 | −11,8 % | 0 | 2068,91 | +6,6 % | 7 |

Sazby zůstaly při kalibraci objemů na 2,4 % hodnoty nákladu u Suezu, 0,75 % u Panamy a 0,45 % u Kielu. Přepočet představuje zátěž při rezervaci celé trasy. Měsíc fyzického proplutí a měsíc rezervace se mohou lišit. Část souhrnného obchodu simulace nemá jednotlivé námořní zásilky. Podíl paliv je proto vysoký, zejména u Korejského průlivu a Suezu. Shoda souhrnné hmotnosti nebo příjmů neověřuje skladbu komodit.
