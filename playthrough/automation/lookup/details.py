"""Strict 0.4.58 item lookup payload (official desktop 0x55b61d..0x55d64a).

The three NPC sections are labelled Found, Drop and Shared by the desktop.
Percentages are hundredths of one percent, not one-in-N denominators.
"""

class Reader:
    def __init__(self, data):
        if not isinstance(data, bytes) or len(data) > 60000:
            raise ValueError('Unsupported lookup payload.')
        self.data, self.offset = data, 0

    def take(self, width):
        end = self.offset + width
        if end > len(self.data):
            raise ValueError('Truncated item lookup reply.')
        value = self.data[self.offset:end]
        self.offset = end
        return value

    def number(self, width=1):
        value, place, padding = 0, 1, False
        for byte in self.take(width):
            if byte in (0, 255) or (padding and byte != 254):
                raise ValueError('Invalid lookup number.')
            if byte == 254:
                padding = True
            else:
                value += (byte - 1) * place
            place *= 253
        return value

    def text(self):
        value = self.take(self.number()).decode('latin1')
        if any(ord(char) < 32 or ord(char) == 127 or 128 <= ord(char) < 160 for char in value):
            raise ValueError('Invalid lookup label.')
        return value


def parse_item_details(payload):
    """Parse atomically: malformed/extended layouts never become partial facts."""
    reader = Reader(payload)
    if reader.number() != 1:
        raise ValueError('Not an item lookup reply.')
    result = {}
    for section in ('found', 'drops', 'shared'):
        rows = []
        for _ in range(reader.number()):
            npc, rate = reader.number(2), reader.number(2)
            if not npc or rate > 10000:
                raise ValueError('Invalid NPC or lookup percentage.')
            rows.append(dict(npcId=npc, percent=rate / 100))
        result[section] = rows
    recipes = []
    for _ in range(reader.number()):
        shop = reader.text()
        eons, gold = reader.number(3), reader.number(3)
        ingredients = []
        for _ in range(reader.number()):
            item, amount = reader.number(2), reader.number(3)
            if not item or not amount:
                raise ValueError('Invalid recipe ingredient.')
            ingredients.append(dict(itemId=item, amount=amount))
        recipes.append(dict(shop=shop, eons=eons, gold=gold, ingredients=ingredients))
    result['recipes'] = recipes
    result['ingredientFor'] = [reader.number(2) for _ in range(reader.number())]
    result['soldBy'] = [reader.text() for _ in range(reader.number())]
    result['questRewards'] = [reader.text() for _ in range(reader.number())]
    result['gathering'] = dict(maps=reader.number(2), spots=reader.number(2), chests=reader.number(2))
    if reader.offset != len(payload):
        raise ValueError('Unsupported extra item lookup fields.')
    return result


def add_names(details, catalog):
    """Preserve server IDs and distinguish local display-name enrichment."""
    items = {row['id']: row['name'] for row in catalog['items']}
    npcs = {row['id']: row['name'] for row in catalog['npcs']}
    for section in ('found', 'drops', 'shared'):
        for row in details[section]:
            row['name'] = npcs.get(row['npcId'], 'Unknown NPC')
    for recipe in details['recipes']:
        for row in recipe['ingredients']:
            row['name'] = items.get(row['itemId'], 'Unknown item')
    details['ingredientFor'] = [dict(itemId=item, name=items.get(item, 'Unknown item'))
                                for item in details['ingredientFor']]
    return details
