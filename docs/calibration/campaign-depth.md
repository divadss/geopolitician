# Dostupnost front, délka nasazení a vojenská úmrtí

Další měření a pravidla popisuje [příprava a pokračování vojenských operací](campaign-continuation.md).

## Metoda

Vycházíme z [předchozího měření posil](reinforcements.md). V každé dvojici mají běhy stejné státy, datum začátku 1. ledna 2000, stejný horizont a shodnou počáteční hodnotu generátoru. Hra si vybírá spojence, cíle, trasy i mírové podmínky. Pouze ve společné válce Ruska a Číny proti USA je vstup Číny vynucen před prvním krokem. Žádné úpravy neumožňují hráči ovládat přesuny.

[Podrobný výstup](campaign-depth-results.csv) obsahuje celkové výsledky a [rozklad rozdílů](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/campaign-depth-effects.csv) odděluje vliv délky bojů, průměrné síly v přímém kontaktu a počtu pozemních úmrtí na osoboden. [Kontrola měřítka](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/campaign-strength-results.csv) srovnává nasazení se [sedmi historickými údaji](field-strength.csv). Výchozí svět, výzbroj a nashromážděné síly se od historických válek liší. Míry úmrtnosti nelze spolehlivě odvodit z celkového historického počtu vojenských úmrtí bez znalosti počtů nasazených v jednotlivých dnech.

```sh
dotnet build src/WorldSim.Cli -c Release
python3 scripts/test-ground-calibration.py
python3 scripts/ground-calibration.py --quick --jobs 3 --out .local/depth --baseline docs/calibration/reinforcement-results.csv
python3 scripts/ground-calibration.py --joint-seeds 42 17 81 22 --jobs 2 --out .local/depth-joint --baseline docs/calibration/reinforcement-results.csv
```

Souhrny obsahují 12 a 4 řádky v tomto pořadí. V první dávce je také hodnota 2000 společného scénáře. U historických kontrol se používá jedna hodnota generátoru. Krátký a dlouhý test Indie proti Pákistánu sdílejí prvních 71 dní.

## Osm změn a jejich mezní podmínky

1. **Trasy.** Po třech dnech čekání na přeplněný průjezd lze z poslední potvrzené pozice zkusit jinou trasu. Vynechá se ucpaný region, zachovají se práva tranzitu, skutečná doba pochodu a zpoplatnění. Při rozjetém úseku se průběh nezahodí. Bez dostupné objížďky zůstává původní plán.
2. **Jiné bojiště.** Po nejméně 21 dnech ztráty kontaktu se při měsíční kontrole porovnávají dosažitelné sousední vstupy do protivníkova území. Plánovač ověřuje cestu skutečné volné jednotky i zásobovací trasu. Zůstává historie původní bitvy i politický cíl. Samotná letecká podpora nesmí bránit přehodnocení.
3. **Příměří.** Podporovaný a nesplněný cíl snižuje ochotu k nové místní přestávce. Po vypršení sjednané lhůty roste po dobu 90 dní pravděpodobnost obnovení bojů při neúspěšných jednáních. Nadále platí požadavek na oprávnění obou vlád, přijaté dohody a zmrazení konfliktu. Sloupec `expiredWithoutMandate` je podmnožinou `ceasefireDays`. Udává dny, kdy všechny otevřené fronty čekaly po vypršení lhůt a alespoň jedna hlavní země nemohla vydat nový mandát.
4. **Mobilizace.** Od 60. do 240. dne frontového nasazení roste kapacita povolávání až o 50 % podle intenzity válečného úsilí. Na chybějící žold lze přesměrovat nejvýše čtvrtinu investiční části vojenského rozpočtu. Součet výdajů zůstává stejný. Zálohy, pracovní síla, výcvik a politické schválení dál omezují počet vojáků.
5. **Předmostí.** V zámořské kampani lze po týdnu přidávat vlny z již připlulých oddílů podle síly na moři a zásobování. Při posilování zůstává nejméně pětina aktuálního součtu v záloze na moři. U přímé přepravy na konkrétní pobřeží může plout více konvojů po dokončení nakládky osob a techniky. Počet současných plaveb se odvíjí od dostupného loďstva, nejvýše čtyři na operaci. Po obsazení odděleného ostrova lze po týdnu a při trvajícím mandátu jednou zkusit návrat. Vyžaduje samostatnou přepravu. Změnu kontroly nad územím vyhodnocuje běžný výsledek boje.
6. **Posádky a přepravovaní vojáci.** Záchrana závisí na připravenosti, zásobách, poměru sil, dostupných nepoškozených plavidlech a blízkosti pobřeží. Riziko pro přepravované vojáky se dělí mezi přepravní kapacity. Počítají se jen dostupné oddíly na moři ve stejné kampani. Vylodění vojáci už spadají do pozemního střetu. `NavyDeaths` je členění podle služby, `TransportDeaths` podle příčiny.
7. **Ranění.** Dostupnost péče kombinuje polní pomoc (55 %), zdravotní pokrytí v domovském regionu (25 %) a evakuaci (20 %). Dlouhé trasy, izolace a nedostatek zásob evakuaci zhoršují. Zatížení péče mění riziko následného úmrtí. Úmrtí v následujících sedmi dnech se odečtou od raněných a připíší k měsíci zranění.
8. **Historické nasazení.** V každém dni se odděluje přítomnost na bojišti od přesunu. `peakGround` sleduje přiřazené pozemní síly po příjezdu, `peakBeach` část z nich připlulou po moři, `firstBeach` první den takového nasazení a `peakTheatre` všechna přítomná přiřazená vojska včetně zámořské kampaně. `peakReserve` je nejvyšší celostátní počet mobilizovaných během války. Součet maxim jednotlivých zemí nemusí nastat v jednom dni. Nenastoupení spojence se liší od účasti bez nasazení.

Uvedené prahy, váhy, velikosti přepravních skupin a tempo růstu jsou parametry hry. V produkčním výpočtu nejsou tabulky zvláštních výsledků pro konkrétní války.

## Kalibrace a její omezení

Při ladění dopravy se ukázalo, že hra počítala cestu britských posil z Jižní Georgie, i když tam vojáci nebyli. Pokus s 5 655 vojáky proto do srovnání nepatří. Po opravě výchozího přístavu musí britská expedice absolvovat celou plavbu. [Imperial War Museums](https://www.iwm.org.uk/history/a-short-history-of-the-falklands-war) uvádí 4 000 vyloděných od 21. května 1982, nikoli nutně za jediný den. Proto je vhodné vedle první vlny kontrolovat i pozdější sílu předmostí.

Při potopení křižníku General Belgrano uvádí stejné muzeum více než 300 mrtvých. [Podrobnější souhrn](https://en.wikipedia.org/wiki/ARA_General_Belgrano) uvádí 323 mrtvých včetně dvou civilistů a 772 zachráněných, tedy přibližně 29,5 % zemřelých. Při modelové dostupnosti záchrany 0,70 vychází pro samotné potopení podíl (0,88 − 0,36 × 0,70) × (0,72 − 0,35 × 0,70) ≈ 29,8 % před zaokrouhlením. Hodnota 0,70 je zvolený příklad. Jeden případ neposkytuje reprezentativní vzorek pro ostatní třídy plavidel, zásahy bez potopení ani pro ztráty přepravovaných jednotek.

U srovnání počtu účastníků sledujeme řád velikosti. Například americké síly v oblasti Perského zálivu zahrnovaly i podporu a historickému tažení předcházelo soustředění sil. V testu vyhlašují země válku na začátku hry bez těchto příprav. Když se spojenec nepřidá, tabulka nechá jeho počet prázdný.

## Kontrolní scénáře

Tabulka ukazuje dny s přímým pozemním kontaktem a všechna vojenská úmrtí. Historické sloupce se řídí [definicemi podkladů](ground-reference.csv). Tam, kde UCDP zahrnuje i civilní oběti bojů, uvádíme pro orientaci zvlášť součet vojenských a civilních úmrtí modelu. Ani tento součet nemá totožnou metodiku.

| Scénář | Dny kontaktu před → po | Vojenská úmrtí před → po | Historické srovnání |
| --- | ---: | ---: | --- |
| Indie a Pákistán, 71 dní | 58 → 58 | 1 187 → 1 118 | COW 1 172, odchylka modelu −4,6 % |
| Falklandy, 83 dní | 8 → 26 | 2 → 49 | COW 1 001 |
| USA a Irák, 45 dní | 9 → 21 | 351 → 789 | COW 7 173 |
| Indie a Pákistán, až 1 096 dní | 291 → 291 | 7 937 → 7 020 | Delší běh bez přímé reference |

Na Falklandách první britská vlna čítala 1 762 vojáků, na předmostí se jich současně nacházelo až 3 523. Argentinské maximum 1 888 zůstává hluboko pod historickými více než 10 000. V Iráku vzrostla účast na souši ze 185 700 na 543 501 osobodnů v přímém kontaktu. Americké maximum v oblasti dosáhlo 21 821 osob, zatímco skutečné přípravy v roce 2003 zahrnovaly přes 340 000 osob v celé oblasti. Británie se v simulaci nepřidala.

Po ztrátě cesty do Araratu plánovač v konfliktu Ázerbájdžánu a Arménie změnil směr na Sjunik a následně na Vajoc Dzor. Dny přímého pozemního kontaktu vzrostly z 93 na 191, vojenská úmrtí ze 144 na 191. Spolu se 14 civilními úmrtími zůstává výsledek pod referencí UCDP 7 646. U Itálie proti Vatikánu zůstalo za 30 dní nula vojenských úmrtí.

## Rusko a Čína proti USA

Hlavní běh s hodnotou generátoru 2000 trval od 1. ledna 2000 do 23. února 2002. Po 784 dnech došlo k příměří pod dohledem. První kontakt připadl na 6. ledna 2000. Čína vystoupila z války 1. ledna 2002. Polská strana ubránila Pomořské vojvodství. Pozemní střet skončil 6. listopadu 2000. Ve zbývající části války se nová pozemní fronta neotevřela. Hra zaznamenala 380 dní s bojovou akcí, 169 dní námořních a 88 dní leteckých akcí. Tyto kategorie se mohou překrývat.

| Strana | Vojenská úmrtí před | Vojenská úmrtí po | Ranění po |
| --- | ---: | ---: | ---: |
| Rusko | 15 668 | 12 415 | 27 867 |
| Čína | 13 834 | 10 040 | 13 797 |
| USA | 5 048 | 3 759 | 6 139 |
| Dalších 17 spojenců USA | 3 108 | 2 564 | 6 948 |
| Celkem | 37 658 | 28 778 | 54 751 |

Celkový pokles o 8 880 (23,6 %) je nejvýraznější u námořnictva, kde úmrtí klesla z 22 565 na 16 975. Při přepravě se snížila z 8 183 na 5 382. Tyto dvě řady nelze automaticky sčítat, protože první třídí podle služby a druhá podle příčiny. Celkem je zahrnuto i 715 úmrtí na následky zranění a 13 nebojových úmrtí. Mimo vojenskou bilanci hra eviduje 904 civilních úmrtí. Záznamy obsahují 279 potopení, 520 poškození lodí a 1 497 ztracených letadel. Opakovaně poškozené plavidlo může mít více záznamů.

Přímý pozemní kontakt zabral 201 dní. V dalších 563 dnech nebyla otevřená pozemní fronta a 19 dní chyběly síly jedné strany. Denní kontrola začíná den po vyhlášení války a končí před datem dohody. Přímý kontakt představoval 5 393 090 osobodnů. Z poklesu pozemních úmrtí z 5 864 na 5 377 připadá po zaokrouhlení 192 na kratší trvání, 82 na menší počet účastníků za den a 212 na snížení počtu úmrtí na osoboden. Rozklad je účetní a neodděluje kauzální vliv jednotlivých změn pravidel.

### Citlivost na počáteční hodnotu generátoru

[Výsledky pěti variant po zemích](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/campaign-joint.csv) zahrnují i datum vystoupení Číny a bilanci techniky. Všechny skončily příměřím pod dohledem. V některých dnech probíhaly pozemní střety současně na dvou místech.

| Hodnota | Bojiště na souši | Trvání války ve dnech | Dny kontaktu | Pozemní úmrtí | Vojenská úmrtí celkem |
| ---: | --- | ---: | ---: | ---: | ---: |
| 2000 | Polsko | 784 | 201 | 5 377 | 28 778 |
| 42 | Severní Mariany a Polsko | 574 | 261 | 5 832 | 28 548 |
| 17 | Severní Mariany | 630 | 182 | 457 | 21 964 |
| 81 | Norsko a Polsko | 721 | 196 | 5 758 | 26 942 |
| 22 | Polsko | 693 | 181 | 4 914 | 28 703 |

Medián vojenských úmrtí poklesl z 37 169 na 28 548. Pozemní medián se mírně zvýšil z 5 339 na 5 377, ačkoli ve čtyřech z pěti dvojic bylo pozemních úmrtí méně. Pořadí běhů podle počtu úmrtí se změnilo. Medián délky přímého kontaktu klesl z 208 na 196 dní a medián účasti vzrostl ze 4,92 na 5,17 milionu osobodnů. Pět běhů ukazuje citlivost modelu na vývoj konfliktu. Nelze z nich odvodit očekávané ztráty ve skutečné válce.

## Co zůstává nejisté

V [devíti historických srovnáních](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/campaign-comparison.csv) zůstávají kromě krátkého testu Indie a Pákistánu velké rozdíly. Ve všech čtyřech případech s dostupným srovnáním nasazení byl počet vojáků v oblasti pod historickou referencí. Ve třech dalších případech chyběl v simulaci příslušný spojenec.

- V rusko-ukrajinském scénáři dosáhlo ruské maximum 117 807 oproti historickému soustředění 150–190 tisíc před invazí. Z celkových 420 dní příměří připadlo 390 na čekání po vypršení sjednané doby, kdy chybělo politické oprávnění. Přetrvávající cíl toto omezení neobchází. Model vykázal 11 796 vojenských a 1 357 civilních úmrtí.
- U Etiopie a Eritreje zůstalo jen 14 dní přímého kontaktu. Válka Iráku a Íránu skončila už 23. prosince 2000. Historické konflikty byly výrazně delší. Užitečné bude změřit přípravy před válkou, opětovné otevření fronty po vítězství či stažení a politické důvody uzavření míru.
- Záchrana, ošetření a následná úmrtnost potřebují více samostatných historických vzorků. Plošné zvýšení pravděpodobnosti úmrtí by neřešilo malý počet současně nasazených ani dobu bez bojů.
