# Reakce na nepokoje ve World 2000

[Pokyny vlády](../PLAYER-STATES.md#reakce-na-nepokoje) se vyhodnocují při měsíční politické uzávěrce. V běžné hře se žádná krize nevkládá podle roku, země nebo historického výsledku.

## Kdy vláda jedná

- Celostátní protest má sílu alespoň 51 a organizovanost alespoň 36 ze 100. Vláda reaguje od třetího měsíce. Jednorázový pokyn nebo tlak alespoň 75 umožní dřívější reakci. Předčasné volby, demise a revoluce zůstávají podmíněné délkou mobilizace a situací institucí.
- Samostatnou místní krizi může vyvolat již existující regionální ukazatel nepokojů alespoň 0,65 po dvou měsících. Místní zásah sám nespouští celostátní demisi. Posuzuje se spravované území bez oblastí obsazených cizí mocností.
- Nasazení armády vyžaduje vážnou krizi a dostupné vojsko. Oprávnění vychází z vojenské vlády, nesvobodného režimu s omezenými občanskými právy nebo platného mimořádného režimu pro veřejný pořádek či občanský konflikt. Kontrola je společná pro všechny země. Jde o zjednodušení vnitrostátního práva.
- Vyjednávání a ústupky samy nevytvářejí zranění ani zadržení. Výsledek závisí na legitimitě a odolnosti institucí. Ústupky stojí vládu část politické podpory. Násilný zásah může protest krátkodobě utlumit i vyvolat další odpor.

## Účetnictví a čas

Počet přítomných obyvatel zahrnuje běžné demografické změny a migraci. Výpočet odděluje již zadržené a obyvatele čekající na ošetření. Úmrtí a zranění se připisují právě jednou do společné civilní bilance. Nevytvářejí bojové dny. Nová hlášení uvádějí měsíční přírůstky, vazba a paměť představují stav. Po změně mandátu se následky dál vyhodnocují.

Parametry jsou modelové předpoklady. V klidném měsíci zůstane ve vazbě polovina předchozího počtu po zaokrouhlení dolů. Paměť represí klesá o 1,5 % měsíčně a radikalizace o 6 %. Opakovaný zásah ovlivňuje jen zbývající část stupnice. Regionální paměť zvyšuje napětí a nespokojenost u místních hnutí, radikalizace zvyšuje protestní tlak a riziko pádu vlády. Současné omezení práce se uplatní na práci zbývající po započtení stávek. Investiční sankce po závažném incidentu trvají šest měsíců a působí přes existující rozhodování zahraničních investorů.

## Reprodukce

Spouštět z kořene repozitáře po sestavení CLI v režimu Release. Poslední nepovinný parametr označuje měsíc jednorázového zvýšení síly a organizovanosti protestů v testovací skupině.

```sh
for seed in 1701 8137; do
  dotnet run --no-build -c Release --project src/WorldSim.Cli -- unrest-audit data/scenarios/00-world.json "$seed" 36 > "baseline-$seed.csv"
  dotnet run --no-build -c Release --project src/WorldSim.Cli -- unrest-audit data/scenarios/00-world.json "$seed" 36 13 > "stress-$seed.csv"
done
```

Obě varianty používají denní krok celého světa. Zátěžová varianta ve 13. měsíci vybere podle tehdejších podmínek 12 demokracií a 12 nedemokratických zemí s armádou. Každá ze čtyř strategií připadne třem vládám z každé skupiny. Složení se mezi semeny může lišit. Příkaz kontroluje rozsahy, zánik zákazů, zaúčtování obětí a možnost obnovit svět. Měsíční reakce na pokračující krizi se započítávají opakovaně.

## Výsledky od ledna 2000 do ledna 2003

Všechny čtyři finální běhy dokončily 36 měsíčních uzávěrek se 198 zeměmi. Pro každé semeno se všech 2 376 řádků prvního roku mezi variantami shodovalo. Běžné běhy zahrnují celý svět. Zátěžové řádky zahrnují jen vybraných 24 zemí od vložení krize do konce běhu. Počet reakcí počítá měsíce s rozhodnutím vlády, takže dlouhý protest může mít více reakcí.

| Běh | Reakcí | Jednání | Ústupky | Policie | Armáda | Zatčení | Zranění | Úmrtí | Uvalení sankcí |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Běžný 1701 | 103 | 70 | 16 | 17 | 0 | 5 277 | 1 468 | 44 | 1 |
| Běžný 8137 | 97 | 68 | 13 | 16 | 0 | 3 708 | 352 | 6 | 0 |
| Zátěž 1701 | 95 | 40 | 20 | 33 | 2 | 6 096 | 697 | 9 | 1 |
| Zátěž 8137 | 102 | 40 | 13 | 44 | 5 | 20 543 | 4 435 | 211 | 4 |

V běžných bězích se vlády zabývaly protesty v 10 a 14 zemích. Při jednom pokusu o vojenský zásah armáda odmítla. V zátěžových skupinách armáda zasáhla sedmkrát, dvanáctkrát odmítla a ve 28 případech nebyly splněny podmínky nasazení. U všech reakcí založených na jednání a ústupcích byly přírůstky zatčení, zranění a úmrtí nulové.

První zátěžový průchod měl příliš plošné zákazy a opakované zásahy rychle vyčerpávaly stupnici. Po zpřísnění podmínek prodloužení, oddělení násilné eskalace a zmenšení přírůstků u vysokých hodnot klesl součet měsíců se zákazem za všechny regiony z 206 na 114 a z 231 na 102. U semene 8137 kleslo maximum paměti ze 100 na 54,65 a radikalizace ze 100 na 38,46. Před úpravou i po ní byly u každého semene stejné země a pokyny.

Dvě semena posloužila ke kontrole účtování a chování krajních stavů, ale nestačí k určení historické četnosti vzácných vojenských zásahů. Zátěžová skupina není náhodným vzorkem světové populace. Četnost obětí i délku zadržení je třeba posuzovat jako modelové předpoklady.
