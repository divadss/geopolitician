# Kontrola světové války po úpravách

15. prosince 2026 · World 2000 · [původní audit](AUDIT-COALITIONS.md) · [nová měření](calibration/coalition-audit-after.csv)

**Ve dvou testech s 97 účastníky zůstala zachována jediná válka.** V obou případech se přidaly další regiony a část členů odešla před uzavřením míru. U žádného vyhodnoceného regionálního záznamu nechybělo pravidlo pro ztráty. Mezi protivníky jsem v celých měsících členství nezaznamenal žádné dodávky sledovaného průmyslového zboží ani fakturovanou energii.

## Výsledky čtyř vyvolaných krizí

| Scénář | Členové za celou válku | Přímo zapojeno | Nejvíce přímo za den | Regiony | Odchody před mírem | Mír |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| Původní pakty | 20 | 20 | 17 | 0 | 4 | 5. 1. 2002 |
| Řetěz smluv | 85 | 83 | 59 | 0 | 31 | 2. 3. 2002 |
| Společné vyhlášení, vzdálená kampaň | 97 | 95 | 69 | 8 | 19 | 2. 6. 2001 |
| Společné vyhlášení, regionální konflikt | 97 | 18 | 9 | 11 | 13 | 28. 4. 2001 |

Regiony jsou odlišná místa evidovaná v epizodě včetně později ukončených konfliktů. Vzdálená kampaň může probíhat bez regionálního konfliktu. Odchody zahrnují ukončení mandátu i separátní příměří. Přímá účast vyžaduje záznam za alespoň jeden den.

| Kontrolní ukazatel | Před úpravou | Po úpravě |
| --- | ---: | ---: |
| Regionální válka, nepokryté záznamy účasti za celou válku | 404 z 935 | 0 z 1 805 |
| Regionální válka, přímo zapojené země | 6 | 18 |
| Regionální válka, dvojice s dodávkami zboží / energií za první rok | 330 / 194 | 0 / 0 |
| Vzdálená válka, dvojice s dodávkami zboží / energií za první rok | 332 / 205 | 0 / 0 |
| Vzdálená válka, nejvyšší přímá účast za den | 95 | 69 |
| Vyvolaná krize s původními pakty, první spojenci | 6. 2. 2000 | 18. 2. 2000 |

V posledním řádku byl první kontakt v obou verzích 17. února. Nově vyhlášení otevře konzultace a vláda obránce musí po kontaktu požádat o pomoc. Při řetězení smluv se počet členů zvýšil ze dvou na 24, 48, 71 a 85. Státy ve vzdálenějších článcích smluv se rozhodovaly dobrovolně. Čerstvá regionální krize i tentokrát skončila bez vyhlášení války.

## Co se změnilo

1. **Ztráty.** Pro nově zapojenou zemi v regionu se doplní její pravidlo jen tehdy, když v katalogu žádné nemá. Stejná kombinace země a regionu se v jednom dni doplní jednou. Pokrytí pravidlem nezaručuje historickou přesnost výsledku.
2. **Obchod.** Příslušnost k opačným stranám se promítá do obchodních kontrol, energetiky, komerčního obchodu s jídlem, investičního rizika a civilních vztahů. Humanitární pomoc má samostatné účetnictví. Odchod ruší překážku z této války. Jiné zákazy mohou zůstat v platnosti.
3. **Regiony.** Místní účastníci mohou otevřít vlastní konflikt tam, kde scénář obsahuje příslušnou regionální dvojici. Má vlastní termíny, přerušení a důsledky pro místní obyvatele. Výsledek nepřevádí území na vedoucí stát koalice.
4. **Vyjednávání.** V nové diplomatické krizi se zaznamená pozvání před konečným rozhodnutím. Vlády mohou odmítnout. Při střetu závazků má přednost silnější nabídka. Hra si odmítnutí pamatuje a další pokus podmiňuje změnou okolností.
5. **Mír.** Partneři hlasují, někteří se zavazují ke společnému míru. Ostatní mohou za splnění podmínek sjednat separátní příměří. Ztráta mandátu může vést k odchodu. Dřívější vstupy a odchody zůstávají v historii.
6. **Náklady.** Rozpočtová složka reaguje na rozsah účasti a trvání konfliktu. Kronika ji označuje jako odhad nákladů. Částka se nepřičítá znovu k výdajům státního rozpočtu.
7. **Zprávy.** Zpravodajství a noviny seskupují současná rozhodnutí podle války. Filtrování prohledává původní záznamy. V diplomacii lze rozlišit členy, přímou účast a přislíbenou pomoc. V historii jsou uvedené i ukončené mandáty.

## Rozsah ověření

V deseti tříletých bězích bez vyvolané krize vzniklo celkem 46 nových mezistátních válek. Největší konflikt měl 21 členů. V původní verzi jich bylo 26. Zátěžové testy se 97 státy používají umělé vztahy a pakty.

| Seed | 2000 | 2001 | 2002 | 2003 | 2004 | 2005 | 2006 | 2007 | 2008 | 2009 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Nejvíce členů před změnou | 6 | 2 | 5 | 23 | 3 | 23 | 23 | 26 | 3 | 3 |
| Nejvíce členů po změně | 5 | 2 | 4 | 16 | 3 | 17 | 18 | 21 | 3 | 3 |

Reálná produkce je součet měsíčních výsledků celého světa za uvedené období. Každý rozdíl se počítá vůči totožné variantě bez úvodní krize. Zahrnuje nepřímé změny a další události včetně období po válce. Náklady v kronice jsou samostatný odhad za dobu trvání příslušné války.

| Varianta | Rozdíl produkce za 12 měsíců | Rozdíl za 36 měsíců | Odhad nákladů v mld. USD |
| --- | ---: | ---: | ---: |
| Původní pakty | −0,905 % | −1,518 % | 9,58 |
| Řetěz smluv | −0,668 % | −1,085 % | 5,96 |
| Vzdálená kampaň | −1,774 % | −1,397 % | 6,39 |
| Regionální konflikt | −1,151 % | −1,005 % | 1,14 |

Výsledky pocházejí z [auditního skriptu](../scripts/coalition-audit.cs) za období 1. 2. 2000 až 1. 2. 2003. Nastavení experimentů a příkazy jsou v [původním auditu](AUDIT-COALITIONS.md#reprodukce-a-meze-auditu). Nový sloupec `exits` eviduje odchody před společným mírem. Záznamy zůstávají i po odchodu ve sloupcích `members` a `entryDates`. Všech 19 běhů prošlo kontrolami kapacity, dat, duplicity, souběhu stran a měsíční obnovitelnosti. Samostatně prošly testy účasti po obnovení dat, protichůdných pozvánek, příměří a zobrazení zpráv.

**Meze výkladu.** Vznik nových regionálních konfliktů, význam délky války pro výdaje, rozhodovací prahy a pravděpodobnosti jsou [herní předpoklady](M4.md#coalition-settlement-and-accounts). Čtyři vyvolané války mají odlišné složení. Samotné počty zemí nevysvětlují rozdíly v nákladech. Deset krátkých běhů stejného výchozího světa nestačí ke stanovení historické četnosti světových válek.
