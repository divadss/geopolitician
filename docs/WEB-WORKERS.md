# Web Workers ve World 2000

**Doporučení.** Ponechat stávající workery mapy. Největší naměřené zdržení při hledání nastalo po prvním znaku. Prioritu má příprava vyhledávacích klíčů a českých popisků. Pro tuto část stojí za další ověření worker s vlastním indexem.

## Co už běží mimo hlavní vlákno

- [MapLibre](https://maplibre.org/maplibre-gl-js/docs/API/functions/getWorkerCount/) má vlastní fond workerů. V instalované verzi je pro Edge výchozí počet jeden. MapLibre dostává například popisky území jako URL přes `setData`.
- [Vlastní načítání dlaždic](../web/src/vector-tiles.ts) používá pro úrovně dlaždic do 5 včetně připravené soubory PBF. Pro vyšší úrovně spouští [tiles-worker.ts](../web/src/tiles-worker.ts). Worker si načte podklady, drží až čtyři nedávné buňky, vytváří dlaždice a předává jejich binární obsah. Zrušení požadavku potlačí opožděnou odpověď. Výpočet, který už synchronně běží, se tím nepřeruší.
- Na hlavním vlákně zůstávají Vue, volání mapového API a práce s DOM. [Živý pohled](../web/src/live-view.ts) skládá změny do stávajících dat a zachovává odkazy na nezměněné řádky. Výpočet světa provádí server v C#.

## Měření

Test běžel na místním World 2000, AMD Ryzen 9 3900X, Windows, Edge 159.0.4402.55 bez viditelného okna, 1 366 × 768 se softwarovým vykreslováním SwiftShader. Výsledky popisují tento počítač a zatížení. Chování na mobilu z nich nelze určit.

**Hra.** V obou jazycích proběhlo pět otevření atlasu po novém načtení stránky. Měří se doba od vyvolání události `input` po aktualizaci Vue v následující mikrouloze, po dostupnosti dat. Čas neobsahuje stahování ani vykreslení pixelů. První dotaz je „p“, dalších devět na jedno otevření pokrývá dopisování i změny celého dotazu.

| Jazyk | První znak, medián | První znak, rozsah | Další vstupy, medián | Další vstupy, P95 |
|---|---:|---:|---:|---:|
| Čeština | 40,6 ms | 37,4–40,9 ms | 1,4 ms | 1,8 ms |
| Angličtina | 23,2 ms | 19,6–35,5 ms | 1,2 ms | 2,0 ms |

Při každém načtení byl zaznamenán jeden worker s adresou typu blob. Při dalším přiblížení Česka se načetl i vlastní modul pro dlaždice. Rozdíl mezi jazyky je podnět k profilování překladu popisků. Měření neurčuje podíl jednotlivých funkcí.

**Laboratoř.** Každý řádek zahrnuje 30 párů měření ve střídavém pořadí po čtyřech zahřívacích párech. Měřil se jeden požadavek najednou v prázdné kartě nad předem staženými daty. Kód kontroluje shodu obou výsledků mimo měřený úsek. U indexu kontroluje i obsah klíčů po každé sérii. Hodnoty jsou v milisekundách. P95 je 29. seřazený výsledek z 30.

- **Lokálně** je čas do dostupnosti výsledku na hlavním vlákně.
- **Worker celkem** zahrnuje přípravu zprávy, předání, výpočet a návrat výsledku včetně případného sloučení.
- **Výpočet** měří dobu ve workeru po přijetí vstupu do zahájení odpovědi.
- **Odeslání** je synchronní trvání volání `postMessage` na hlavním vlákně. Neobsahuje přípravu dat ani převzetí odpovědi. Nelze z něj určit celkovou dobu blokování hlavního vlákna.


| Úloha | Lokálně | P95 | Worker celkem | P95 | Výpočet | Odeslání |
|---|---:|---:|---:|---:|---:|---:|
| Vytvoření indexu z objektů | 5,205 | 5,660 | 12,920 | 15,230 | 4,872 | 3,000 |
| Parsování a index ze tří přenesených bufferů | 9,713 | 10,655 | 9,537 | 10,545 | 9,325 | 0,035 |
| Dotaz nad hotovým indexem | 0,295 | 0,410 | 0,360 | 0,480 | 0,303 | 0,010 |
| Seskupení a řazení regionálních značek | 0,670 | 0,880 | 10,737 | 11,880 | 0,750 | 2,915 |
| Barevná pásma regionálního HDP | 0,072 | 0,170 | 0,617 | 0,720 | 0,215 | 0,010 |
| Změny při otevření Česka | 0,330 | 0,520 | 0,907 | 1,265 | 0,327 | 0,025 |
| Celý pohled s regionální vrstvou | 6,540 | 7,770 | 18,705 | 25,575 | 6,510 | 0,040 |

Sloupce bez označení P95 obsahují mediány. Založení testovacího workeru včetně načtení modulů a první odpovědi trvalo při jednom startu **14,94 ms**. Tento čas je mimo tabulku a zahrnuje obsluhu modulů přes Playwright.

- Vyhledávací vzorek zahrnoval 3 465 regionů z adresáře zemí, 1 162 míst a 1 787 objektů infrastruktury. Celkem 6 414 klíčů. Prohledává původní názvy i české aliasy a vrací nanejvýš 40 indexů. Nezahrnuje sestavení českých popisků, akce Vue ani dynamické zdroje, proto nelze jeho čas odečítat od času prvního znaku ve hře.
- První dvě varianty začínají v jiném bodě. Buď už existují objekty, které se do workeru kopírují, nebo má příjemce výhradní přístup ke třem blokům JSON o celkové velikosti 1 088 838 bajtů. U druhé varianty byl worker rychlejší v 16 z 30 párů. Hlavní přínos spočívá v možnosti uvolnit hlavní vlákno během sestavování indexu. Zrychlení odezvy celé aplikace zatím ověřeno nebylo.
- Seskupení zpracovávalo 3 634 vstupních značek bez jejich rozmisťování do mapy. U barev se vypočítalo pásmo pro 3 470 hodnot. Varianta s workerem zahrnuje zabalení hodnot do `Float64Array`, přenos, návrat `Uint8Array` a spojení s identifikátory. Změny stavu MapLibre a vykreslení jsou mimo měření.
- Test JSON používá skutečné odpovědi HTTP bez síťové prodlevy. Rozdílová aktualizace pro Česko měla 69 484 bajtů, plný pohled s vrstvami `layers=16&metric=gdp` 1 784 423 bajtů. Přenos vstupních bajtů je levný, vrácení rozsáhlého stromu objektů celé porovnání prodlužuje. Dekomprese živých zpráv SignalR nebyla součástí tohoto testu.

## Co bych změnil jako první

1. **Vyhledávání v atlasu.** [AtlasFinder.vue](../web/src/observer/AtlasFinder.vue) vytváří při prvním neprázdném dotazu klíče, popisky i obsluhu kliknutí pro celé seznamy. [AtlasDesk.vue](../web/src/observer/AtlasDesk.vue) po zavření dialogu komponentu odstraní. Statická data jsou už uložená v paměti, připravené klíče se při dalším otevření vytvoří znovu. Nejprve bych uložil klíče mimo dialog, oddělil je podle jazyka a verze atlasu a formátoval popisky jen pro maximálně 40 výsledků. V češtině bych v [localLocation](../web/src/observer/place-names.ts) nahradil opakované procházení všech zemí mapou názvů. Tento návrh zatím nemá změřený přínos.
2. **Pokud první dotaz stále zdržuje psaní**, připravit index při otevření hledání. Volitelný worker může sám načíst malý předem vytvořený adresář, případně převzít samostatné bajty. [Přenesený ArrayBuffer](https://developer.mozilla.org/en-US/docs/Web/API/Web_Workers_API/Transferable_objects) už odesílatel nepoužije. Pokud stejná data potřebuje mapa, započítat i případné druhé načtení, parsování a spotřebu paměti. Do workeru posílat jen dotaz, jazyk, verzi a pořadové číslo. Vrátit identifikátory a kategorii shody. Funkce pro kliknutí nelze předat [strukturovaným klonováním](https://developer.mozilla.org/en-US/docs/Web/API/Web_Workers_API/Structured_clone_algorithm).
3. **Zachovat výsledky hledání.** Na hlavním vlákně sloučit geografické výsledky se zeměmi, stranami, organizacemi a zprávami platnými k zobrazenému datu. Zachovat přesné shody před shodami na začátku názvu a ostatními výskyty, pořadí zdrojů a limit 40. Opožděný výsledek zahodit při změně dotazu, jazyka, světa nebo zavření dialogu. Enter nesmí otevřít položku z předchozího dotazu. Při selhání workeru vyhledat lokálně.
4. **Mapu a živé aktualizace zatím ponechat.** Pro značky se už používá vypočtená hodnota Vue. Při běžném posunu se znovu řeší hlavně umístění a překryvy. Samotné volání `setFeatureState`, poloha značek vůči popiskům a vytváření tlačítek ve workeru neproběhnou. U živých změn zachovat kontrolu tokenu, větve a data v [App.vue](../web/src/App.vue). Přesun celého denního snímku by také narušil sdílení nezměněných objektů.

## Jak měření zopakovat

Z kořene projektu se sestaveným serverem i klientem lze použít následující příkazy.

```powershell
dotnet build src/WorldSim.Server -c Release
Set-Location web
npm.cmd run build
$env:WORLDSIM_BROWSER_CHANNEL='msedge'
node tests/bench-workers.mjs > ../.local/workers-lab.json
```

[Spouštěč](../web/tests/bench-workers.mjs) používá dočasnou databázi, testovací přihlášení a server na portu 5097. Přepínač `--lab-only` vynechá měření v uživatelském rozhraní. [Izolované porovnání](../web/tests/worker-lab.mjs) načítá funkce `armyBadges` a `mergeView` přímo ze zdrojů. Pomocné moduly a hlavičky pro přesnější časovač poskytuje Playwright pouze na testovací cestě. Po experimentu se worker i dočasný server ukončí.
