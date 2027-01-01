import { role, tx } from './catalog'

export function officeName(id: string, form: string, title: string) {
  switch (id) {
    case 'presidency': return tx('President of the republic', 'Prezident republiky')
    case 'executive': return role({ id: form, role: title })
    case 'Finance': return tx('Minister of finance', 'Ministr financí')
    case 'Defence': return tx('Minister of defence', 'Ministr obrany')
    case 'Interior': return tx('Minister of the interior', 'Ministr vnitra')
    case 'Economy': return tx('Minister of the economy', 'Ministr hospodářství')
    case 'Healthcare': return tx('Minister of health', 'Ministr zdravotnictví')
    case 'Transport': return tx('Minister of transport', 'Ministr dopravy')
    case 'Research': return tx('Minister of research', 'Ministr pro vědu a výzkum')
    case 'Foreign affairs': return tx('Foreign minister', 'Ministr zahraničí')
    case 'Administration': return tx('Minister of public administration', 'Ministr veřejné správy')
    case 'Education': return tx('Minister of education', 'Ministr školství')
    case 'Social affairs': return tx('Minister of social affairs', 'Ministr sociálních věcí')
    default: return id
  }
}

export function portfolio(id: string) {
  switch (id) {
    case 'presidency': return tx('Propose defence measures and review military decisions requiring your signature.',
      'Navrhujete obranná opatření a posuzujete vojenská rozhodnutí, která vyžadují váš podpis.')
    case 'executive': return tx('Lead the cabinet, appoint ministers, set priorities and direct foreign and defence policy.',
      'Vedete vládu, jmenujete ministry, určujete priority a řídíte zahraniční a obrannou politiku.')
    case 'Finance': return tx('Propose tax rates, contributions and transfers of up to 20% between budget chapters.',
      'Navrhujete sazby daní, odvody a přesuny až 20 % mezi kapitolami rozpočtu.')
    case 'Foreign affairs': return tx('Negotiate a ceasefire, handle trade disputes or propose sanctions.',
      'Jednáte o příměří, řešíte obchodní spory a navrhujete sankce.')
    case 'Defence': return tx('Propose mobilization, procurement, recruitment, doctrine and front priorities. Request up to 10% for defence.',
      'Navrhujete mobilizaci, nákup výzbroje, nábor, doktrínu a priority na frontě. Žádáte až 10 % pro obranu.')
    case 'Interior': return tx('Set border policy, audit contracts, organise emergency services and request up to 8% for public order.',
      'Navrhujete pravidla pobytu a pohybu přes hranice, kontrolujete zakázky a žádáte až 8 % na veřejný pořádek.')
    case 'Economy': return tx('Propose economic priorities, handle trade disputes and request up to 9% for the economy.',
      'Navrhujete hospodářské priority, řešíte obchodní spory a žádáte až 9 % na hospodářství.')
    case 'Administration': return tx('Audit contracts and prioritise public administration. Transfer limit 6%.',
      'Kontrolujete zakázky, navrhujete přednostní financování veřejné správy a žádáte až 6 % pro svůj resort.')
    case 'Healthcare': return tx('Request up to 7% for healthcare and fund emergency services.',
      'Žádáte až 7 % na zdravotnictví a navrhujete krizové financování služeb.')
    case 'Transport': return tx('Prioritise construction or maintenance and request up to 6% for either.',
      'Určujete prioritu výstavby nebo údržby a můžete do nich převést až 6 % z jiné kapitoly.')
    case 'Social affairs': return tx('Request up to 5% for benefits and propose food rationing and emergency relief.',
      'Žádáte až 5 % na sociální dávky a navrhujete příděly jídla i potravinovou pomoc v krizi.')
    case 'Education': return tx('Prioritise education and request up to 4% from another chapter.',
      'Navrhujete přednostní financování školství a přesuny až 4 % z jiné kapitoly.')
    case 'Research': return tx('Request up to 3% from another chapter for research.',
      'Můžete navrhnout přesun až 3 % z jiné kapitoly na výzkum.')
  }
}
