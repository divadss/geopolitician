# Kombinovaná přeprava na frontu ve World 2000

Armáda si přepravu plánuje sama. Do plánování vstupuje závazek vůči konkrétní frontě, už nasazené jednotky, očekávané příchody, volné síly, mandát vlády a rozpočet operace.

## Co se děje během přesunu

1. Plánovač od cíle vyhledá přístupné letiště nebo přístav a navazující pozemní trasu. Zohlední dobu cesty, průchodnost, obsazenost, překládku a dostupnost spojenecké základny. Vstup na území spojence vyžaduje souhlas. Přístup k základně sám o sobě neopravňuje ke vstupu do cizí bitvy.
2. Vojáci se musí dostat k místu nástupu. Další přístav může být rychlejší i při delší plavbě. Při nakládce se současně rezervuje kapacita odesílajícího i přijímajícího terminálu. Část denní kapacity přesunů se ponechá jednotkám připraveným k nakládce.
3. Vojáci mohou letět a těžká technika cestovat lodí. Každá zásilka má svůj čas a obsazuje vlastní kapacitu. Příjezd mužstva nestačí k použití techniky. Zpáteční cesta dopravního prostředku nezahrnuje následný pochod.
4. Pozemní část cesty sdílí denní propustnost s ostatními přesuny. Po uzavření trasy nebo odvolání oprávnění se vracející oddíl přestane počítat do posil.
5. Útočník se musí vylodit. Obránce může využít vlastní letiště, pokud ho stále ovládá a má k němu přístup. Pokud jsou jednotky připravené a mají platný mandát, příprava se při týdenním hodnocení sčítá. Při nepříznivém poměru sil na moři i nadále potřebují vhodnou příležitost. Rozvoj předmostí závisí na délce bojů, zásobování a kontrole moře. Pro mikrostáty zůstává původní prostorový strop.
6. Po neúspěšném výsadku plánovač posoudí jiné pobřeží. Potřebuje novou autorizaci, čas na přesun a dostatečné síly. Respektuje příměří, dosažený cíl a politickou podporu. Pokud po porážce zůstanou všechny pozemní fronty uzavřené alespoň 90 dní a chybí náhradní směr, vláda s nízkou podporou, vyčerpanou armádou nebo bez možnosti nového pověření přehodnotí pokračování v útoku. Platí to pro dosud nenaplněné cíle a u námořní převahy jen v případě, že útočník na moři nepřevažuje. K uzavření míru je dál nutná dohoda.

## Rozsah a omezení

- Vyhledávání od fronty zahrnuje až 18 dní pozemního přesunu v rámci jedné hostitelské země a závěrečný vstup do cílového regionu. Model sdílí kapacitu na úrovni regionů. Samostatné lodě ani jednotlivé lety nesleduje.
- Pro nakládku se ponechává nejvýše čtvrtina denní kapacity přesunů podle čekajícího objemu. Další vlny přicházejí podle podmínek po 3, 7 či 14 dnech. Přehodnocení po neúspěšném výsadku vyžaduje nejméně 28 dní. Jde o parametry modelu, které bude vhodné porovnat s historickými přepravními výkony.
- Den bez otevřené pozemní fronty může zahrnovat boje ve vzduchu nebo na moři, přípravu výsadku i ztrátu politického mandátu. Tento ukazatel sám o sobě neměří zpoždění přepravy.

## Opakování měření

Po sestavení CLI v konfiguraci Release ze složky repozitáře spusťte

```sh
python3 scripts/ground-calibration.py --joint-seeds 2000 17 42 81 22 --jobs 3 --out .local/combined-transport --baseline docs/calibration/campaign-model-results.csv
```

Scénář začíná společným útokem Ruska a Číny na USA. Každý běh pokrývá nejvýše 1 096 dní. Srovnání používá stejné počáteční hodnoty generátoru jako [předchozí kalibrace](campaign-model.md).

## Výsledky

U dvojic je vlevo předchozí verze a vpravo nová. Dny střetů počítají jen kalendářní dny, kdy spolu bojovaly pozemní síly obou stran. Všechny počty vojáků jsou nezávislá denní maxima. Sloupec letecké přepravy zahrnuje vojáky všech účastníků, kteří dokončili přesun na otevřenou frontu.

| Běh | Dny bez fronty | Dny střetů | Letecky na frontě | Čína na pevnině | Čína v první linii |
|---|---:|---:|---:|---:|---:|
| 2000 | 448 → 231 | 285 → 271 | 0 → 278 304 | 5 945 → 80 033 | 3 337 → 53 650 |
| 17 | 398 → 391 | 175 → 147 | 0 → 64 753 | 5 945 → 32 868 | 2 859 → 27 207 |
| 42 | 314 → 518 | 287 → 265 | 0 → 246 745 | 5 946 → 37 851 | 2 944 → 32 131 |
| 81 | 285 → 263 | 397 → 246 | 0 → 407 258 | 5 945 → 47 401 | 3 262 → 40 089 |
| 22 | 396 → 318 | 281 → 283 | 0 → 464 003 | 0 → 95 594 | 0 → 59 572 |
| Medián | 396 → 318 | 285 → 265 | 0 → 278 304 | 5 945 → 47 401 | 2 944 → 40 089 |

U kombinované dopravy se započítává alespoň jeden den navazujícího pozemního přesunu po přistání nebo vylodění. Spojenecký terminál leží v jiné zemi, než která oddíl vyslala. Stejní lidé mohou splnit obě podmínky, proto se maxima nesčítají.

| Běh | Čína v celé operaci dříve → nyní | Přes terminál a po zemi | Přes spojenecký terminál |
|---|---:|---:|---:|
| 2000 | 321 886 → 207 865 | 287 958 | 466 062 |
| 17 | 290 750 → 159 078 | 0 | 0 |
| 42 | 291 172 → 168 986 | 337 966 | 609 219 |
| 81 | 337 073 → 174 602 | 417 087 | 680 378 |
| 22 | 332 398 → 226 848 | 493 298 | 734 681 |
| Medián | 321 886 → 174 602 | 337 966 | 609 219 |

Ve všech pěti bězích dorazily na frontu letecky přepravené posily. Čtyři běhy využily spojenecký terminál i přesun z terminálu po zemi. V běhu 17 se bojovalo pouze na Aljašce. V běhu 42 přibylo 204 dní bez otevřené fronty, přestože letecké i námořní trasy fungovaly. Po ztrátě předmostí může válka pokračovat bez pozemních bojů.

Medián dní bez fronty klesl o 78 dní, medián dní pozemních střetů také klesl o 20 dní. K poklesu přispívá dřívější dohoda po neúspěšné výpravě. Výsledky dokládají fungování přepravy v těchto scénářích. Ke kalibraci absolutních počtů přepravených vojáků je potřeba historické srovnání.
