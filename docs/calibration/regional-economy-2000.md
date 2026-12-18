# Regionální hospodářství na začátku roku 2000

Kontrola proběhla po načtení scénáře, úpravě historických hranic a použití dosavadních regionálních účtů. Z 198 počátečních správ má 190 více než jeden region. Těchto 190 správ zahrnuje 3 462 z celkem 3 470 regionů.

## Pokrytí

Tabulka uvádí počet zemí, v nichž mají všechny regiony stejnou hodnotu. Před porovnáním se HDP a energie přepočítají na obyvatele. Za shodné zde považujeme hodnoty s rozpětím do jedné desetimiliontiny maxima. Malé rozdíly se při zobrazení mohou zaokrouhlit na stejné číslo.

| Ukazatel | Před | Po |
|---|---:|---:|
| Měsíční pracovní doba | 187 | 0 |
| Výchozí technologie | 69 | 0 |
| Mzdový koeficient | 68 | 0 |
| Průmyslový podíl na produkci | 65 | 0 |
| Průmyslový podíl na zaměstnanosti | 65 | 0 |
| Zaměstnanost | 63 | 0 |
| Účast na trhu práce | 64 | 0 |
| Kupní síla | 64 | 0 |
| Spokojenost | 65 | 0 |
| Dostupnost zdravotní péče | 65 | 0 |
| Dostupnost vzdělání | 65 | 2 |
| HDP na obyvatele | 12 | 0 |
| Výroba energie na obyvatele | 70 | 0 |
| Základní spotřeba energie na obyvatele | 27 | 0 |
| Průmyslová spotřeba energie na obyvatele | 27 | 0 |
| Porodnost a úmrtnost | 1 | 0 |

U původních částek zaokrouhlených po rozdělení mezi regiony má význam i širší mez. Rozpětí HDP na obyvatele do 0,1 % mělo 58 zemí, u výroby energie to bylo 80 zemí a u obou druhů spotřeby 171. Částky s takto malými rozdíly mohou dostat nové rozložení. U ostatních ukazatelů vyžaduje výpočet shodu s relativní tolerancí 10⁻¹⁰. Doložené regionální HDP zůstává chráněné zvlášť.

Lichtenštejnsko a Nový Zéland mají v původním scénáři 100% dostupnost vzdělání. Singapur a Nauru mají plnou urbanizaci. Tyto hodnoty zůstávají stejné. V zemích, kde index hustoty dosáhl stropu ve všech regionech, používá rozdělení narození a úmrtí jemnější logaritmickou stupnici hustoty. Celostátní míry zůstávají stejné. Národní podpora vlády, inflace, daňové sazby a měnová politika zůstávají společné. Regionální volební preference nadále zpracovává politická simulace.

## Co je doložené a co dopočítané

[Regionální vstupy](../../data/catalogs/regional-economy-2000.json) doplňují [národní ekonomické řady](opening-economy-completion.md). Zdroje poskytují i dílčí statistiky, ze kterých se regionální hodnoty teprve odvozují. Parametry přepočtu jsou v [RegionalEconomyInputs](../../src/WorldSim.Data/RegionalEconomyInputs.cs).

- **HDP.** [Yale G-Econ 4.0](https://gecon.yale.edu/data-and-documentation-g-econ-project) poskytuje rozložení výroby a obyvatelstva v síti 1° × 1°. Pro rok 2000 používáme `MER2000_40` a `POPGPW_2000_40`. Buňky do 200 obyvatel a bez kladného produktu vynecháváme. Buňku dělíme mezi regiony téže země podle podílů na ploše průniků v souřadnicích mapy. Region musí pokrývat alespoň 100 obyvatel z mřížky a podíly produktu na osobu se v zemi musejí lišit alespoň o 1 %. U 287 regionů ze 17 zemí je výsledkem index produktu na osobu vůči průměru domácích buněk. Vliv omezuje poloviční váha logaritmu indexu. V menších územích je síť příliš hrubá. Tam se používá pouze dostupnost odvozená z urbanizace a hustoty zalidnění.
- **Práce.** Z ILOSTAT používáme dvojice údajů ze stejného šetření, za obě pohlaví dohromady a z posledního dostupného roku 1995–2000. Máme 45 zemí s hodinami v průmyslu a službách, 33 s hodinami podle města a venkova, 40 s pracovní účastí a 40 s nezaměstnaností podle města a venkova. Příznak zlomu řady je přípustný pro srovnání v jednom roce. U pracovní účasti se rozdíl přepočítává na podíl celé populace. Rozdíly mezi městy a venkovem se použijí jen tam, kde chybí regionální členění příslušné veličiny.
- **Hodiny.** Polovinu rozdílu vysvětluje skladba odvětví, polovinu městská a venkovská struktura. U zemí bez průzkumu jsou náhradou mediány rozdílů vůči službám, 1,9 % pro průmysl a 6,8 % pro zemědělství. Městský rozdíl přechází od −1,5 % do +13,4 % podle podílu zemědělství na zaměstnanosti. Jde o zaokrouhlené mediány dvou skupin zemí rozdělených při 15% podílu pracovníků v zemědělství. Odchylka měsíční pracovní doby od národního základu má mez ±15 %. Referenční hodiny se změní stejným poměrem, aby se v prvním měsíci nezměnilo využití kapacity jen vlivem jiného úvazku.
- **Příjmy a služby.** Výkon na obyvatele a dostupnost služeb ovlivňují kupní sílu, vzdělání, zdraví, spokojenost a technologickou úroveň. Mzdový koeficient částečně tlumí rozdíly ve výkonu na pracovníka. Rozložení průmyslu zohledňuje i existující odvětvovou specializaci. Jde o odhady pro chybějící členění. Nedoplňují se umělé odchylky podle názvu, pořadí ani náhodného čísla.
- **Energetika.** [WRI Global Power Plant Database](https://github.com/wri/global-power-plant-database) dokládá 920 elektráren ve 166 regionech 21 zemí s původně téměř stejnou výrobou na obyvatele. Vyžadujeme rok uvedení do provozu před rokem 2000 a bod uvnitř jediného regionu daného státu. Databáze lépe zachycuje elektrárny, které zůstaly v provozu. Instalovaný výkon se mohl změnit. Proto má součet MW na tisíc obyvatel pouze omezený logaritmický vliv na rozdělení výroby. Chybějící záznam nevynuluje výrobu. Rozložení spotřeby vychází z místního výkonu, urbanizace a průmyslu. Objem nasmlouvaný na existujících trasách musí mít zdroj i po přepočtu.

## Zachování národních součtů

Od každé změny se odečte vážený průměr. Při překročení hranice se celá sada změn zmenší stejným poměrem. U životní úrovně, pracovní účasti, HDP na obyvatele a energie vážíme počtem obyvatel, u zaměstnanosti pracovní silou, u průmyslových míst a hodin počtem pracujících, u technologií a průmyslového podílu hodnotou produkce. Tam, kde existují regionální míry nezaměstnanosti, pracovní doba a odvětvové podíly, se z úprav účasti odečte projekce do těchto tří řad. Tím se zachovají i počty pracovních míst a součet hodin. Kontrola zachytila tento případ v Česku.

Kontrola před rozdělením a po něm porovnala v každé ze 190 zemí 15 celostátních součtů včetně vážených součtů spokojenosti a mzdového koeficientu. Největší relativní rozdíl byl pod 10⁻¹⁰. Hodnoty za obyvatele se mohou lišit i v zemích, kde po vyrovnání v domácí síti dostávají všechny regiony 100 % potřebné energie.

## Školství a zdravotnictví v průběhu roku

Při hlubokých škrtech dříve pevná režie spotřebovala celý příděl, i když ještě zbývaly prostředky na omezený provoz. V [modelu veřejných služeb](../../src/WorldSim.Simulation/PublicServiceModel.cs) je režie omezena na 80 % skutečně zaplaceného rozpočtu a současně na pětinu výchozího rozpočtu v běžných cenách. Model předpokládá, že při dočasném uzavření části pracovišť lze pětinu zbývajícího rozpočtu použít na vlastní výuku či léčbu. Od 25 % původního financování se výpočet nemění. Při nulovém rozpočtu zůstává nulová kapacita. Počty zaměstnanců a míst nadále omezují objem služeb.

Ve zvláštním testu jsme ze stejného výchozího stavu posunuli datum vždy na poslední den měsíce a provedli dvanáct měsíčních uzávěrek bez mezilehlých denních událostí. Porovnání zachycuje rozhodnutí při omezeném financování. Jde o simulované počty. Školní stav v prosinci zachycuje poslední přijímací období.

| Země | Ošetření obyvatel v prosinci před úpravou | Po úpravě | Přijatí žáci před úpravou | Po úpravě |
|---|---:|---:|---:|---:|
| DR Kongo | 0 | 2 197 | 0 | 2 995 |
| Moldavsko | 0 | 824 | 10 030 | 10 030 |
| Uganda | 74 103 | 74 103 | 148 297 | 148 297 |

V Libérii, Malawi, Sieře Leone, Zambii a Zimbabwe v tomto běhu na prosincová ošetření veřejný rozpočet nic nevyčlenil. Společná nula proto vychází z finančního výsledku. Soukromá a humanitární péče v těchto číslech zahrnuta není.

## Pětiletá kontrola

Srovnání používá stejné [celostátní vstupy, historické reference a nastavení](opening-economy-completion.md) před přidáním regionálního rozdělení i po něm. Pro roky 2000–2004 jsme použili semena 2000, 42 a 2026. Hlavní běh se semenem 2000 splnil původních 1 790 podmínek za jednotlivé země a 49 souhrnných podmínek. Zkušební omezení režie na polovinu vyplacené částky překročilo v roce 2003 povolenou chybu kumulativního růstu HDP proti roku 2000. Při konečném nastavení klesl medián absolutní chyby z 5,107 na 4,754 procentního bodu při limitu 4,978.

Tabulka ukazuje medián ze tří běhů za rok 2004. V každém z nich jde o medián absolutních chyb vůči referencím za země, které jsou v obou verzích porovnatelné.

| Ukazatel | Zemí | Před | Po |
|---|---:|---:|---:|
| Počet obyvatel | 197 | 0,983 % | 0,983 % |
| Kumulativní růst reálného HDP | 194 | 5,475 p. b. | 5,476 p. b. |
| Nezaměstnanost | 182 | 1,132 p. b. | 1,121 p. b. |
| Reálný příjem na obyvatele | 38 | 4,910 % | 4,806 % |
| Produktivita | 171 | 5,670 % | 5,770 % |
| Výroba elektřiny | 187 | 9,042 % | 9,004 % |
| Devizové rezervy | 168 | 49,508 % | 49,879 % |

Historické srovnání kontroluje země jako celky. Přesnost jednotlivých místních odhadů z něj nelze určit. V hospodářstvích zaměřených na těžbu vycházely rezervy v letech 2001–2003 ve všech třech bězích soustavně vysoko. U zemědělských ekonomik zůstaly rezervy v letech 2001–2004 nízké. Tato odchylka vyžaduje samostatnou kontrolu vnějších účtů.

## Obnovení katalogu

[Generátor](../../scripts/regional-economy.py) vyžaduje Python, `xlrd` a GDAL s knihovnou GEOS. Pro průniky bere geometrii z [herní mapy](../../web/public/maps/regions.geojson) a případné neplatné geometrie opraví v paměti. Při změnách regionálních účtů je třeba znovu ověřit seznam zemí `GAPS`. Skript používá následující soubory v jednom adresáři.

| Soubor | Zdroj |
|---|---|
| `gecon.xls` | [G-Econ 4.0](https://gecon.yale.edu/sites/default/files/files/Gecon40_post_final.xls) |
| `plants.csv` | [WRI](https://raw.githubusercontent.com/wri/global-power-plant-database/master/output_database/global_power_plant_database.csv) |
| `hours.csv` | [ILOSTAT podle odvětví](https://rplumber.ilo.org/data/indicator/?id=HOW_TEMP_SEX_ECO_NB_A) |
| `hour-areas.csv` | [ILOSTAT podle bydliště](https://rplumber.ilo.org/data/indicator/?id=HOW_TEMP_SEX_ECO_GEO_NB_A) |
| `activity.csv` | [ILOSTAT pracovní účast](https://rplumber.ilo.org/data/indicator/?id=EAP_DWAP_SEX_GEO_RT_A) |
| `unemployment.csv` | [ILOSTAT nezaměstnanost](https://rplumber.ilo.org/data/indicator/?id=UNE_DEAP_SEX_GEO_RT_A) |

```sh
python scripts/regional-economy.py vstupy
python scripts/test-world-validation.py
```
