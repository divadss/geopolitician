# Presidential elections at the opening of World 2000

The country catalogue supplies laws and the positions held on 1 January 2000.
Political rights, the legal form of the executive, the current balance of power
and the method used to fill the office are separate. A directly elected head
can serve alongside a premier who needs parliamentary confidence. A military
council can suspend the normal calendar. A new constitution replaces it.

## Evidence and limits

[ETAD 1.0.0](https://yukiyanai.github.io/data_etad/) supplies national ballot
dates. See Higashijima, Shimizu, Washida and Yanai, *Electoral Studies* 96
(2025), 102964. The [Comparative Constitutions Project](https://comparativeconstitutionsproject.org/download-data/),
Characteristics of National Constitutions v5.0, supplies a check against
statutory terms, consecutive and lifetime limits and electoral procedures
(`hosterm`, `hosterml`, `hoselsys`). Use the rules in force in 1999. Do not
substitute a later constitutional text for missing provisions. Review term
resets and transitional arrangements separately.

[The mandate catalogue](../../data/catalogs/presidential-terms-2000.json) adds
68 calendars to the 25 detailed calendars. The former fallback used the date
of accession less 50 days to reconstruct a previous poll. That calculation
confused continuous service with the start of the current mandate. Each
record now separates the last poll leading to office, the start of the
current term, the number of terms counting under current law, a projected
first regular election, and an inauguration. A transition after a decision
already made or a second round still pending has a separate date.

These calendars remain projections internally. The statutory period is
usually better documented than the exact day of swearing in. Dates without
verified contemporary records are scheduling assumptions, especially for
interrupted mandates. Where a first ordinary polling day is known it can
anchor the schedule. Subsequent ordinary dates in these calendars repeat by
anniversary. They can diverge from real dates and election results. The model
does not extrapolate every future holiday, court ruling, term reset or
constitutional amendment.

## At the boundary of the scenario

| Case | What carries across 1 January |
| --- | --- |
| [Chile](https://www.bcn.cl/historiapolitica/elecciones/detalle_eleccion?handle=10221.1%2F63765&periodo=1990-2022) | The two leading tickets polled 47.95% and 47.51% on 12 December. Both contest the 16 January ballot. The incumbent cannot run for an immediate second term. |
| [Guinea-Bissau, first round](https://digitallibrary.un.org/record/404928/files/S_1999_1276-EN.pdf#page=5) and [second round](https://digitallibrary.un.org/record/409439/files/S_2000_201-EN.pdf#page=1) | The first two shares on 28 November were 38.81% and 23.37%. The vote is on 16 January. Acting service carries no elected term. |
| [Guatemala](https://2009-2017.state.gov/j/drl/rls/hrrpt/2000/wha/775.htm) | The 26 December result is already decided. The incoming affiliation takes office on 14 January. |
| [Uruguay](https://www.mef.gub.uy/innovaportal/file/10059/1/usd_7.875_bondsdue2033.pdf#page=88) | The second round on 28 November produced a transfer on 1 March within the same party. Consecutive terms restart with the new holder. |
| [Namibia, result](https://www.ecn.na/wp-content/uploads/2019/07/December-1999-presidential-elections-and-national-assembly-elections.pdf#page=1) and [1998 amendment](https://www.npc.gov.na/wp-content/uploads/2022/06/Act-No.-34-of-1998-Namibian-Constitution-First-Amendment-Act-1998.pdf#page=1) | A third term for the first president was already approved at the polls. The incoming term begins on 21 March. The standing limit stays at two terms. |
| [Mozambique](https://www.eisa.org/storage/2023/05/2001-journal-of-african-elections-v1n1-summary-parliamentry-presidential-elections-mozambique-1999-eisa.pdf?x26267=#page=11) | Voting finished in December. The new term on 15 January counts as the second. |
| [Côte d’Ivoire](https://mjp.univ-perp.fr/constit/ci1999.htm) | The December coup suspended the constitution and dissolved the assembly. The military authority must relinquish power before a civilian transition. |
| [Republic of the Congo](https://1997-2001.state.gov/global/human_rights/1999_hrp_report/congorep.html) | The [transitional council](https://sgg.cg/JO/1998/congo-jo-1998-01-sp.pdf#page=24) serves under an interim authority. No ordinary presidential vote is inferred from a military victory. |

No second-round winner is imported. A fresh mandate requires a viable
candidate and turnout. Registration, exclusions and term limits are applied
before ranking. Lost eligibility of a finalist invalidates the runoff. A
death before inauguration cannot turn a temporary officeholder into a
re-elected president. Waiting periods for a former president advance on
completed transfers and survive saving and reloading.

## Counting rules

* [Argentina](https://www.rpba.gov.ar/files/Normas/Leyes/CNA-1994.pdf#page=25) needs more than 45%, or at least 40%
  with a margin greater than ten percentage points. Under the [1998 Ecuadorian constitution](https://www.asambleanacional.gob.ec/documentos/biblioteca/constituciones-del-ecuador/Constitucion-1998/1998-Documento-original.pdf#page=55)
  the alternative threshold is strictly above 40%. [Nicaragua](https://www.ohchr.org/sites/default/files/documents/hrbodies/hrcouncil/sessions-regular/session52/A-HRC-52-CRP-5-EN.pdf#page=21)
  starts with a 45% threshold, [Costa Rica](https://tse.go.cr/pdf/normativa/constitucion.pdf?zoom_highlight=2026#page=42) requires more
  than 40%, and [Sierra Leone](https://myconstitution.gov.sl/wp-content/uploads/2026/01/THE-CONSTITUTION-OF-SIERRA-LEONE-1991.pdf#page=29) requires at least 55%.
  Compare the unrounded ballots. The [Brazilian second round](https://www.tse.jus.br/legislacao/codigo-eleitoral/constituicao-federal/constituicao-da-republica-federativa-do-brasil)
  uses the final Sunday of the election month. [Finland](https://stat.fi/til/pvaa/2000/pvaa_2000_2004-05-31_tie_001_en.html)
  starts with the 16 January poll and a possible runoff on 6 February.
* [Kenya](https://kfcb.go.ke/sites/default/files/2021-03/Constitution.pdf#page=8) requires a quarter of the vote in at least five
  of eight provinces. [Nigeria](https://www.fcthighcourt.gov.ng/wp-content/uploads/2022/01/Nigeria_Constitution_1999_en.pdf#page=66) requires a quarter in
  at least two thirds of the territorial units and uses state wins to qualify
  a challenger. The model uses represented regions with an electorate, including
  the federal capital. A region where no one voted cannot qualify. If the second
  Nigerian ballot also lacks sufficient breadth, a final ballot decides by votes.
* In [Bolivia](https://web.oep.org.bo/wp-content/uploads/2017/04/Atlas_Electoral_tomo-I_Cap_III-1.pdf#page=3) the sitting legislature chooses between
  the leading tickets if neither won a majority. The chamber is represented
  by the occupied seats in the simulated assembly. Members outside the two
  groups split by policy distance and trust. A tie can require two further
  votes, then the original popular lead decides.
* [Ireland](https://www.irishstatutebook.ie/eli/cons/en/html) eliminates the lowest-ranked nominee
  and redistributes votes. [Sri Lanka](https://www.parliament.lk/files/pdf/constitution/constitution-upto-19th.pdf#page=90) counts lower
  preferences for the top two on the same ballot. The model estimates
  transfers and exhausted preferences from affinity, credibility and trust.
  It does not store individual ballot papers.
* A referendum confirms or rejects a nominee in the opening systems of
  [Egypt](https://en.wikisource.org/wiki/Constitution_of_Egypt_of_1971/1980-MAY-22), [Syria](https://www.refworld.org/legal/legislation/natlegbod/1973/en/38517) and
  [the Maldives](https://www.refworld.org/reference/annualreport/usdos/1999/25281). A rejected nominee must be replaced.
  Parliamentary support, loyalty, real approval and media control affect
  nomination and confirmation. A party congress cannot renew the same mandate
  a second time.
* [Panama](https://constitucion.te.gob.pa/constitucion-vigente/) illustrates the difference between
  sitting out two terms, being limited to one consecutive term as in
  [Tajikistan in 1999](https://www.ecoi.net/en/file/local/1048720/1504_1217939026_constitution-of-the-republic-of-tajikistan-last-amended-1999.pdf#page=11), and a permanent bar.
  Other checks include [Tunisia](https://data.ipu.org/election-summary/HTML/2321_99.htm), [Peru](https://2009-2017.state.gov/j/drl/rls/hrrpt/1999/398.htm),
  [Kazakhstan](https://cdn.osce.org/sites/default/files/f/documents/e/a/14771.pdf#page=7), [Georgia](https://cdn.osce.org/sites/default/files/f/documents/1/2/15579.pdf#page=3),
  [Senegal](https://mjp.univ-perp.fr/constit/sn1999.htm), [Moldova](https://constcourt.md/public/ccdoc/hotariri/en-Judgment-72016-in-English-final86c86.pdf#page=21),
  [Uganda](https://www.judiciary.go.ug/files/downloads/Constitution_of_Uganda_1995.pdf#page=75) and [Tanzania](https://www.kituochakatiba.org/sites/default/files/2022-02/Constitutionalism%20in%20East%20Africa%202000.pdf#page=32).

Territorial counts and transfers run on voting days only. Opening rosters
are priors, including the Movement contest and the Venezuelan transitional
vote. Votes against all candidates are not nominees. Public mandates and
ballots contain only political affiliations.
