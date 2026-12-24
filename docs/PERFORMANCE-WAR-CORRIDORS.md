# Přesuny, zásobování a letectvo ve velké válce

Referencí je verze `5d43fe0`. Měření používá svět roku 2000, semeno 42 a běžný denní krok se zapnutými událostmi. Veškeré uvedené mezipaměti lze zahodit při načtení uložené hry. Simulace zachovává individuální výpočty pohybu, spotřeby, dostupnosti techniky a ztrát.

## Pořadí úprav a kontrolní podmínky

| Bod | Provedení |
|---:|---|
| 36 | Profil bojů odděluje zásobování, vybavení, výpočet výsledku, vyhodnocení a účtování. |
| 37 | Podrobnosti rozlišují přípravu polních jednotek, taktiku, výsledek a ztráty posádek. |
| 38 | Zámořské přesuny mají vlastní časy výběru terminálů, příprav, přepravy, řazení a odeslání. |
| 39 | Počítadla zachycují opakované použití, sestavení i zneplatnění tras. Kontrola závislostí má samostatný čas. |
| 40 | Skript porovnává otisky pro různé počty procesorů. Volitelně kontroluje také mezistavy. |
| 1 | Pro běžnou pozemní trasu se uchovává ověřený zbytek cesty podle mobility a pozice kolony. |
| 2 | Zpětný index regionů vyřadí dotčené cesty při uzavření regionu nebo ztrátě průjezdu. |
| 3 | Kolony sdílejí ověřené pozemní úseky stejného směru a mobility. Časově omezené a kombinované cesty mají úplnou kontrolu. |
| 4 | Index se obnoví po 21 použitích, po pěti bez zásahu nebo po dosažení limitu 8 192 položek. Pevné úseky mají limit 4 096. |
| 5 | Kontrola dosažitelnosti se opakuje jednou pro stejný výchozí region, mobilitu a frontu. |
| 6 | Pro vstup do nepřátelského regionu se sdílejí sousední dosažitelné komponenty. Každá zachová první přípustný vstup. |
| 7 | Ranní rezervace pochodů se upraví o změny trasy, časů, polohy a počtu vojáků. Nové příkazy mění samostatnou kopii. |
| 8 | Nezávislé návratové trasy lze hledat souběžně. Společný rozpočet i kapacita se čerpají v pořadí rozkazů. |
| 9 | Zpětné hledání k přijímacím uzlům ukládá předchůdce a délku úseku. Úplná cesta vzniká až u terminálu. |
| 10 | Přístavy a letiště sdílejí denní kontrolu týlu a základny. Oprávnění pro daný boj a zbývající kapacita se posuzují zvlášť. |
| 11 | Seznam čekajících jednotek podle místa nástupu se aktualizuje i po částečném nalodění. |
| 12 | Průběžné součty konvojů sledují tažení, cíl vylodění a operační prostor. |
| 13 | Matice vzdáleností pokrývá 48 největších leteckých uzlů. Ostatní dvojice používají stejný geografický výpočet. |
| 14 | Výběr tří odjezdových terminálů zachovává pořadí podle nákladů, případné kapacity a identifikátoru. |
| 15 | Uložený přístup k frontě se ověřuje i proti zamítnutým průjezdům a změnám čekání. Při shodě nevznikají nové slovníky závislostí. |
| 16 | Účastníci bojů připravují inventáře nezávisle. Pevné složení techniky se obnoví při změně platnosti záznamu. |
| 17 | Námořní schopnosti se sdílejí pro stejný stav armády. Odpočet strategické zálohy zůstává místní. |
| 18 | Přítomné jednotky se určují podle státu, fronty, regionu a přesné verze armády. |
| 19 | Nezávislé požadavky zásobování lze řešit souběžně. Jakmile dva požadavky sdílejí kterýkoli region, všechny používají jedinou frontu podle ceny. |
| 20 | Síť toku používá sousedící dvojice hran a znovupoužitelné pracovní pole. Při shodné ceně zůstává stejné pořadí. |
| 21 | Denní zásobování sdílí zázemí, izolované oblasti a přístup ke skladům. |
| 22 | Zatížení léčení vojáků se sečte v jednom průchodu. |
| 23 | Pro každou základnu existují dvě meze doletu podle možnosti tankovat. Konečný dolet se posuzuje pro konkrétní letouny. |
| 24 | Obrana vybírá mezi stíhačkami v původním pořadí a ověřuje aktuální volnou dráhu a počet strojů. |
| 25 | Vzdálenosti ke stejné mezizákladně se počítají jednou za den pro danou dvojici míst. |
| 26 | Souběžné pozorování používá vlastní pracovní pole. Spojenci dostávají výsledky až po dokončení pozorování. |
| 27 | Fronta úkolů využívá pořadové číslo při shodě priorit. Neproveditelný let uvolní místo dalšímu kandidátovi. |
| 28 | Zůstatek bojových letů se aktualizuje při každém čerpání. Přidělení strojů základnám sdílí výpočet zbytků včetně neobsazené části. |
| 29 | Hledání pochodu využívá číselné identifikátory uzlů pro průjezdnost i délku úseků. |
| 30 | Graf toku, hodnocení účastníků a uspořádání letadel používají souvislá pole. |
| 31 | Pracovní pole pro souběžný průzkum se po skončení vracejí vyčištěná do sdíleného fondu. |
| 32 | SIMD zpracuje součiny pro připravenost, morálku, únavu a nedostatek zásob. Součty probíhají v původním pořadí. |
| 33 | Dokončené kolekce denních bojů, dílen a příspěvků předají obsah výsledku bez další kopie, pokud to velikost dovolí. |
| 34 | Velká hledání na vlastních mapách nezanechají trvale velká pole na pracovním vlákně. |
| 35 | Počet pracovníků závisí na objemu úloh a dostupných procesorech. Malé dávky se vyhodnotí postupně. |

## Zopakování

Spustit v kořeni repozitáře po sestavení Release. Každá sada používá nový výstupní adresář.

```bash
DOTNET_PROCESSOR_COUNT=2 python3 scripts/check-performance.py .local/rocni-42 --checkpoints --cases world:365 control:125 global:31
python3 scripts/check-performance.py .local/paralelni-42 --workers 1 2 4 --cases world:40 global:31 control:31
```

Při porovnání dvou verzí se k druhému běhu přidá `--baseline` s adresářem prvního běhu. Obě verze musí podporovat požadované kontrolní body. Kontrolní otisk se počítá mimo dobu denního kroku. Profil zapisuje i vnořené fáze, které se do celku znovu nepřičítají. Sloupec `hit_percent` udává podíl opětovného použití mezi případy, kdy se hledala uložená hodnota nebo vznikl nový záznam.


## Odhalená odchylka

První varianta rozdělila zásobování podle propojených sítí. Při shodných cenách mohou i dvě fyzicky oddělené sítě ovlivnit pořadí vyhodnocení přes společný cílový uzel a zpětné hrany. V původním pořadí se pak součty zaokrouhlí jinak. V testu světové války se ve 203. dni poprvé lišil vojenský stav. Rozdíl se týkal šesti zásilek, jednoho skladu a vytížení dvou front. Počty vojsk i bojů byly stejné po celý rok.

Opravu hlídá test `FieldSupplyPreservesGlobalTiesAcrossTwoDisconnectedDepotNetworks`. Pro kontrolu samotného přidělování proběhlo mimo herní svět také porovnání 20 000 generovaných sítí se starým algoritmem. Ověřovalo pořadí tras a přesné objemy první vlny před doplňkovým rozvozem.

Hlavní srovnání začíná od prvního dne v obou verzích. Diagnostické uložení samotného objektu světa do JSON a načtení do nového enginu po 180. dni dalo už v referenční verzi odlišný další krok. Tato zkratka proto neslouží jako ověření shody. Nešlo o test obnovy z běžného úložiště hry.

## Světová válka, 365 dní

Srovnání používá dvě souběžné verze Release na různých dvojicích jader s `DOTNET_PROCESSOR_COUNT=2`. Při ročním běhu běžely i další kontroly. Časy ukazují výsledky na tomto stroji. Součet doby denních kroků vynechává vytvoření světa, první vyhlášení války, kontrolní otisky a zapisování výsledků. Medián a P95 vycházejí z běžných dní po prvním týdnu bez měsíčních uzávěrek.

| Ukazatel | Před | Po | Změna |
|---|---:|---:|---:|
| Součet výpočtů za rok | 427,37 s | 381,96 s | −10,6 % |
| Celý proces včetně kontrol | 445,66 s | 399,38 s | −10,4 % |
| Medián běžného dne | 1 088 ms | 960 ms | −11,7 % |
| P95 běžného dne | 1 854 ms | 1 596 ms | −13,9 % |
| Průměr měsíční uzávěrky | 3,176 s | 3,205 s | +0,9 % |
| Spravované alokace za rok | 79,62 GB | 56,67 GB | −28,8 % |
| Nejvyšší RSS vzorkované po dnech | 867 MiB | 876 MiB | +1,1 % |
| Přesuny | 212,27 s | 200,31 s | −5,6 % |
| Boje | 83,79 s | 79,01 s | −5,7 % |
| Letectvo a ztráty | 71,50 s | 42,05 s | −41,2 % |
| Plánování přídělů | 5,52 s | 6,77 s | +22,6 % |

Největší úsporu přinesla fáze letectva a ztrát. Přesuny stále tvoří největší část času. Objem vytvořených objektů klesl, špička rezidentní paměti zůstala mírně vyšší. Absolutní časy nelze přenášet mezi stroji. Celkový čas ani medián dne nedosáhly původního odhadu 280–340 s za rok a 700–850 ms za den.

### Shoda stavu

Porovnání zahrnulo každý den datum, počty válek, účastníků, front, front se skutečným bojem, útvarů, přidělených útvarů, přesouvaných útvarů a mobilizovaných vojáků. Oba běhy souhlasily navzájem i s uloženou referencí. Otisky celého světa zachovávají hodnoty čísel a pořadí polí, klíče slovníků jsou seřazené.

| Den | SHA-256 obou verzí |
|---:|---|
| 125 | `088BBCA6060204740E5CC5AD3A5AC78F1CEF81758A2F5BABAB05536A1704C5ED` |
| 180 | `7E1AD046243DCC7EB30191C18CEDD5EB39F47DB35AC8918325F7D0E6AFEB0CA0` |
| 270 | `E7A29583F98278CF479360C59C9B5ED7DEED8B9A140AB8B617CA3D5E31638814` |
| 365 | `40EF02BB9B1A4D10AF08AAF3B4736495B4A3767E5E122FC152851E3E9B931C6A` |

## Kratší scénáře

| Scénář | Součet kroků před → po | P95 běžného dne | Alokace před → po |
|---|---:|---:|---:|
| Kontrolní svět, 125 dní | 23,61 → 21,69 s | 125 → 85 ms | 1,92 → 1,61 GB |
| Všechny státy proti USA, 31 dní | 29,72 → 27,16 s | 783 → 633 ms | 4,48 → 3,20 GB |
| Světová válka, prvních 125 dní ročního běhu | 116,40 → 112,16 s | 1 383 → 1 567 ms | 16,03 → 10,60 GB |
| Světová válka, samostatné opakování 125 dní | 93,60 → 86,57 s | 1 041 → 1 044 ms | 15,97 → 10,49 GB |

Při samostatném opakování byly prohozené dvojice jader a neběžely další testy. Medián běžného dne klesl ze 691 na 586 ms. Vyšší P95 z prvních 125 dní ročního testu se zde projevil jen minimálně (+0,3 %). Otisk i denní počty se shodují.

Kontrolní svět i válka všech států proti USA se shodují v denních počtech i konečném otisku. Pro ověření souběhu se zvlášť spustily tři konfigurace počtu logických procesorů .NET (1, 2 a 4) na 40 dnech světové války, 31 dnech kontrolního světa a 31 dnech všech států proti USA. Otisky v každé trojici souhlasily. Tato zkouška ověřuje determinismus, neposuzuje škálování na fyzických jádrech. Roční běhy měly vždy dva logické procesory. Ve všech případech se použilo semeno 42, zkouška tedy nepokrývá každou možnou historii.

## Dvacet pozorovatelů

Lokální server s dočasnou databází a dvaceti vybranými státy. Obě verze začínaly ze stejného scénáře, válečná zkouška webu používá semeno 2000. Měří se medián pěti denních vln, v každé vlně P95 z dvaceti pozorovatelů. Měsíční příkaz se měří jednou a dopočítává celé zbývající období.

| Scénář | Denní HTTP před → po | Od denního příkazu před → po | Měsíční HTTP před → po | Od měsíčního příkazu před → po |
|---|---:|---:|---:|---:|
| Kontrolní svět | 225 → 156 ms | 342 → 249 ms | 802 → 370 ms | 4,72 → 5,03 s |
| Světová válka | 177 → 130 ms | 696 → 576 ms | 931 → 905 ms | 17,89 → 18,38 s |

Denní odezva v této dvojici vyšla nižší, dokončení měsíčního příkazu trvalo déle. U HTTP jde o jednu dvojici měření na sdíleném stroji. Webové rozhraní ani formát přenosu se v této změně neupravovaly.
