# Rešerše historických dat pro Geopolitician

Tato složka je předávací místo pro agenta s přístupem k internetu. Rešerše vyžaduje jen čtení zdrojů, editaci textu a Git. Katalogy načítané hrou se aktualizují při samostatné integraci na počítači s buildem.

```text
data/research/
  README.md
  BACKLOG.md
  PROGRESS.tsv
  targets.tsv
  party-platforms-coverage.tsv
  schema/packet.schema.json
  templates/packet.json
  examples/m4-local-demography/czechia-2000/packet.json
  inbox/<task-id>/<batch-id>/packet.json
  inbox/<task-id>/<batch-id>/attachments/
```

## Zadání pro agenta na druhém počítači

1. Vyber úkol z [pořadníku](BACKLOG.md), začni prioritou P0. [Seznam konkrétních mezer](targets.tsv) obsahuje výchozí ID a katalogy k porovnání. Před rešerší zkontroluj aktuální katalog a existující dávky v [inboxu](inbox/README.md).
2. Vytvoř `inbox/<task-id>/<batch-id>/packet.json` z [šablony](templates/packet.json). Jedna dávka patří jednomu úkolu a soudržnému souboru regionů, zemí nebo ukazatelů. Název dávky zvol podle tématu, území a období, například `grl-vital-1999-2001`.
3. Dohledávej v oficiálních archivech, zákonech, statistikách a dobových výročenkách. U každého použitého čísla, data nebo tvrzení zapiš vydavatele, přímý odkaz, příslušnou stranu, tabulku či řádek, období, jednotku a rozsah území. U později revidované statistiky uveď vydání. Podklad připoj jen tehdy, když lze jeho kopii dále šířit. Ostatní zdroje odkaž a popiš přesným lokátorem.
4. **Pokud údaj nelze dohledat, udělej kvalifikovaný co nejpřesnější odhad.** Použij nejlepší doložené náhradní podklady, například okolní roky, vyšší územní celek s doloženým podílem nebo srovnatelné území se stejnou definicí. Uveď, kde a jak jsi hodnotu hledal, postup a případný výpočet, předpoklady, důvěru v odhad a pokud to jde, rozpětí. Číselný bodový odhad uveď jen tehdy, když ho podklady unesou. Pokud lze určit pouze rozmezí, zapiš je a nech `value` prázdné hodnotou `null`. Pokud důkazy neposkytují ani obhajitelný odhad, zachovej `unresolved` a vysvětli proč. U historických právních skutečností lze odhadnout například interval účinnosti z archivních dokladů. Samotné znění, podpis ani právní status vyžadují zdroj.
5. Ulož každý samostatný fakt jako záznam v `records`. Zachovej původní hodnoty, jednotky i místní označení. Uváděj ID z registru hry. Při neurčeném přiřazení uveď název ve zdroji a `mapping: "unresolved"`. Odděl odlišné definice, více dobových variant a soupeřící zdroje. Odliš dobově doloženou absenci od mezery v pramenech.
6. Zkontroluj dávku proti [schématu](schema/packet.schema.json), pokud máš nástroj pro JSON Schema. V běžném editoru nebo přes `python -m json.tool cesta/k/packet.json` lze bez buildu ověřit syntaxi. Ručně ověř soulad ID adresáře s dávkou, jedinečnost ID záznamů a zdrojů, existenci všech citovaných ID, pořadí dat a návaznost na katalog. Vlož jen soubory své rešeršní dávky. [Vyplněný příklad](examples/m4-local-demography/czechia-2000/packet.json) ukazuje již známý údaj.

## Nové požadavky a sledování práce

- **Pořadník se průběžně rozšiřuje.** Když přibude požadavek na dohledání dat, doplň do [pořadníku](BACKLOG.md) jeho ID, prioritu, požadované údaje, období, pokrytí a výchozí podklady. Založ mu řádek v [evidenci postupu](PROGRESS.tsv). Jednotlivé nové mezery s konkrétním herním ID lze rozepsat v [seznamu mezer](targets.tsv).
- **Po každé dávce aktualizuj evidenci postupu.** U každého úkolu uveď stav, datum aktualizace, cesty k odevzdaným dávkám, stručně co je hotové a co zbývá nebo brání dokončení. Dávky můžeš předávat průběžně i v rámci částečně hotového úkolu. U profilů politických stran aktualizuj také [pokrytí po všech zemích](party-platforms-coverage.tsv).
- **Pravidelně commituj a pushuj na dohodnutou větev.** Pushni každou zkontrolovanou dávku hned, jak je připravená k použití. Pokud rešerše trvá déle, nejpozději na konci pracovního dne pushni použitelné části a aktuální evidenci. V každém commitu přidej změněné dávky i jejich stav v evidenci, případně nové zadání. Tak může integrátor pracovat s hotovými daty už během rešerše.

| Stav v `PROGRESS.tsv` | Význam |
| --- | --- |
| `open` | Úkol čeká na zahájení. |
| `in-progress` | Rešerše probíhá. |
| `partial` | Část podkladů je v repozitáři a v `remaining` je uvedeno, co dál dohledat. |
| `ready` | Rešerše je hotová a dávky jsou připravené k integraci. |
| `blocked` | Postup brání konkrétní překážka uvedená v `remaining`. |
| `integrated` | Podklady jsou zapracované do herních dat. Stav potvrzuje integrátor. |

Pomlčka označuje dosud nevyplněnou položku. Sloupec `batches` obsahuje relativní cesty od `data/research/`, oddělené středníkem. Dávku můžeš dohledat i podle jejího `batch_id`. Po sloučení změn z více počítačů zkontroluj, že každý úkol má v evidenci právě jeden řádek a že v něm zůstaly cesty ke všem dávkám.

## Formát a rozlišení výsledků

| Hodnota `status` | Použití |
| --- | --- |
| `documented` | Hodnota nebo událost přímo doložená zdrojem. |
| `published-estimate` | Odhad nebo rekonstrukce převzatá od vydavatele. |
| `qualified-estimate` | Odhad zpracovaný agentem s dohledatelnými podklady a metodou. Pole `estimation` je povinné. |
| `documented-absence` | Výslovně doložená absence uvedená ve zdroji. |
| `unresolved` | Výsledek bez dostatečných podkladů. Do `notes` patří prověřené prameny a důvod, proč nelze údaj odhadnout. |

- `subject.id` je kód vlády, regionu, uzlu nebo organizace z repozitáře. U nového jevu použij jednoznačný čitelný identifikátor ve `record_set` a přiřazení popiš v `notes`. Místní rozsah může být přesný, širší nebo užší než hranice herního regionu.
- `period` popisuje období hodnoty. Datum zveřejnění a datum přístupu patří ke zdroji. U ročních údajů použij přesnost `year` a hranice roku. U odhadované účinnosti použij interval nebo částečnou přesnost a uveď, co znamenají hranice.
- `record_set` spojí pole stejného dokumentu nebo srovnatelné alternativy. Podpis, vstup v platnost, konec a jednotlivé strany mohou být samostatné záznamy se stejným `record_set`. Při rozporných číslech vytvoř jeden záznam pro každou doloženou variantu s totožným ukazatelem a obdobím a rozpor popiš v `notes`.
- Používej stálé anglické klíče ukazatelů, například `demography.births.crude-rate`, `transport.airport.passengers` nebo `agreement.effective-date`. Použitá jednotka musí zachovat význam zdroje, například `births_per_1000_people`, `people`, `tonnes`, `TEU`, `CZK_current`. Zápis nulové naměřené hodnoty je `0`. Doložená absence a neznámý údaj používají `null` s příslušným stavem.
- Historická fakta patří do správného roku. Pro výchozí stav ověř platnost k **1. lednu 2000**. Statistická měření preferují roky **1999 a 2000**, související události a časové řady mají časový rozsah v konkrétním úkolu.
- Při práci s historickou mapou používej [atlas](../../web/public/maps/atlas.json) a [výchozí scénář](../scenarios/00-world.json). Územní kódy opisuj přesně, i když obsahují znak `?` nebo `+`. Politická jurisdikce, skutečná civilní správa a statistické pokrytí jsou samostatné údaje.

## Předání k integraci

Rešeršní dávka obsahuje zdroje, jednotlivá fakta a otevřené otázky v `open_questions`. Aktualizaci `data/catalogs/`, scénářů, sestavených map a kontrolní běh provádí integrátor. Pro integraci používej odpovídající katalogy a importéry uvedené v [pořadníku](BACKLOG.md) a příkazy z [datové dokumentace](../../docs/DATA.md). Rešeršní data mohou být zpracována po jednotlivých dávkách.
