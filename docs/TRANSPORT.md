# Regionální doprava ve World 2000

V detailu země nebo regionu otevřete **Doprava**. V přehledu státu lze vybrat jednotlivý region. Při spuštění světa jsou k dispozici výchozí skóre, odhad počtu aut a názvy řek. Výkony dopravy, splavnost a platby odpovídají poslednímu uzavřenému měsíci. U starších uložených her se údaje doplní při další uzávěrce.

## Jak číst skóre

| Ukazatel | Význam |
| --- | --- |
| Pokrytí dálnicemi a železnicí | Odhad dostupnosti daného druhu dopravy v regionu na stupnici 0 až 100. Nulové pokrytí dálnicemi stále dovoluje jízdu po běžných silnicích. |
| Kvalita dálnic a železnic | Odhad stavu příslušné infrastruktury na stupnici 0 až 100. Lepší silnice snižují spotřebu paliva, lepší železnice přebírá část nákladu ze silnic. Obojí se promítá do nabídek průmyslových dodavatelů. |
| Aut na 1 000 obyvatel | Odhad počtu osobních aut. Při změně reálného příjmu na obyvatele nebo dostupnosti dopravy se každý měsíc vyrovná 1/72 rozdílu vůči nové úrovni. |

Celostátní skóre a počet aut na obyvatele jsou průměry vážené přítomným obyvatelstvem. Přepravní výkony a spotřeba se sčítají. Skóre nevyjadřuje procento plochy regionu ani délku sítě. Simulace nevytyčuje jednotlivé silnice, koleje nebo spoje.

## Měsíční přeprava a energie

U 810 regionů ve 33 zemích čerpá World 2000 alespoň jeden vstup z [dopravních statistik za rok 1999](calibration/pozemni-doprava-2000.md). Počet aut na tisíc obyvatel vychází podle dostupnosti z místní registrace nebo z průměru širšího území. U sítí se hlášená délka v kilometrech převádí na odhad dostupnosti. Chybějící údaje dál odhaduje model podle obyvatelstva, rozlohy, urbanizace, dopravních sítí a ekonomického výkonu. Kvalita a náklady staveb jsou odhady.

- Nájezd aut vychází z jejich počtu, kupní síly, ceny paliv a uskutečněných silničních cest návštěvníků. U návštěvníků se předpokládá průměrně 2,2 cestujícího na auto a 85 km na každém konci cesty. U odhadovaných vnitrostátních spojů mezi pevninami bez pozemního propojení v atlasu se počítá s trajektem a 25 km příjezdové cesty na každém konci. Přejezd má vlastní jízdné a vyžaduje volnou kapacitu na obou terminálech. Měsíční kapacita odhadovaného terminálu odpovídá 2,5 % obyvatel regionu.
- Nákladní výkon se odhaduje z poslední reálné průmyslové výroby, dodaného průmyslového zboží a skutečných dodávek souhrnné jednotky jídla. Vzdálenost vnitrostátní přepravy průmyslové produkce je odhadem 80 až 550 km podle rozlohy země. Jednotka jídla odpovídá pro tento přepočet 1 000 tunám. Náklad se rozdělí mezi řeku, železnici a silnice.
- U 50 států USA a federálního distriktu vychází nájezd a výchozí spotřeba osobních aut z [údajů FHWA](calibration/pozemni-doprava-2000.md#usa-a-portoriko). Jinde model počítá před úpravou za kvalitu silnic s 9,2 litru na 100 km jízdy autem. U nákladu předpokládá všude 36, 6 a 4 litry na 1 000 tunokilometrů na silnici, železnici a řece. Převod na rafinovaná paliva je 9,5 kWh/l. Při kladné výchozí bilanci se základní nájezdy a přepravní výkony kalibrují nejvýše na 65 % ropných produktů mimo výrobu elektřiny. Výpočet nahradí odpovídající část výchozí poptávky. Při nedostatku paliv se vykázaný výkon i spotřeba krátí podle pokrytí spotřeby v zemi. Obchodní dodávky se zpětně nepřepočítávají.

## Splavnost

Podle atlasu a mapy řek má v úvodním scénáři 84 regionů odhadovaný přístup ke komerční plavbě na Dunaji, Rýnu, Labi, Mississippi nebo Jang-c’-ťiangu. Jde o výběr úseků. Region bez uvedené řeky nemá v tomto modelu říční přepravu.

Při plné splavnosti se na řeku převádí 16 % místního nákladního výkonu, v zemi bez námořního terminálu 28 %. Náklad na říční přepravu je odhadem o 55 % nižší. Úspora se promítá do místní složky ceny přepravy při výběru obchodního partnera. Výpočet používá meteorologické údaje společné s energetikou a měsíční výkyv vodní hladiny společný pro danou řeku. Sucho omezuje kapacitu postupně, povodeň ji sníží na 15 % a led na 8 %. Zbývající náklad přebírá železnice a silnice.

## Veřejné stavby

Vláda porovnává objem dopravy, nedostatek pokrytí či kvality a cenu čtyř druhů projektů. Přednost má rozestavěný projekt. Vláda v demisi ani vláda nad dluhovým limitem nezahajuje novou stavbu. Po údržbě má doprava k dispozici přibližně čtvrtinu zbývajícího investičního limitu podle priorit vlády. Skutečné čerpání závisí také na dostupnosti průmyslových vstupů. Pokud více projektů sdílí stejného dodavatele, rozdělí se mezi ně skutečná platba podle velikosti objednávek.

| Druh stavby | Minimální počet měsíčních splátek | Změna po dokončení |
| --- | ---: | --- |
| Rozšíření dálnic | 42 | +6 bodů pokrytí |
| Rozšíření železnice | 48 | +6 bodů pokrytí |
| Obnova dálnic | 24 | +9 bodů kvality |
| Obnova železnice | 30 | +9 bodů kvality |

Místní příprava přidá 0 až 12 měsíců podle reprodukovatelného odhadu pro daný region, měsíc zahájení a druh stavby. Délka se stanoví při první platbě. První síť v regionu dostane kvalitu 55. Všechna skóre jsou omezena na 100 bodů. Projekt a uhrazené částky zůstanou v regionu i při změně vlastníka.
