"""One interpretation of complete inventory counts; unknown is never empty."""

def inventory_counts(snapshot):
    bag=snapshot.get('inventory')
    if not isinstance(bag,dict) or bag.get('unsupported') or not isinstance(bag.get('items'),list):return None
    totals={}
    for row in bag['items']:
        if not isinstance(row,dict):return None
        item,amount=row.get('id'),row.get('Amount')
        if type(item) is not int or item<=0 or type(amount) is not int or amount<0:return None
        totals[item]=totals.get(item,0)+amount
    return totals
