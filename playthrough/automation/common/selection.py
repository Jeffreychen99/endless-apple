"""Explicit command-line or interactive target selection; never automatic ranking."""
import sys
import signal


def format_choices(choices):
    """Display names only; internal routing identities never become menu text."""
    return '\n'.join(f'  {index}. {label}' for index,(_,label) in enumerate(choices,1))


def choose(query, choices, flag, input_fn=input, *, title='Choose a target:', prompt='Target name or number: ', default=None):
    if query:return query
    available=format_choices(choices)
    if not choices:raise ValueError('No configured targets are available.')
    if not sys.stdin.isatty():raise ValueError('Choose '+flag+' explicitly. Available:\n'+available)
    print(title+'\n'+available,flush=True)
    # No session exists at the menu. A takeover's SIGINT must interrupt input,
    # rather than merely setting a launcher's flag while input blocks forever.
    previous=signal.signal(signal.SIGINT,signal.default_int_handler)
    try:answer=input_fn(prompt).strip()
    finally:signal.signal(signal.SIGINT,previous)
    if not answer and default is not None:return default
    if answer.isdecimal() and 1<=int(answer)<=len(choices):return choices[int(answer)-1][0]
    matches=[key for key,label in choices if answer.casefold() in (label.casefold(),label.split(' / ',1)[0].casefold())]
    if len(matches)==1:return matches[0]
    if len(matches)>1:raise ValueError('Several targets share that name; choose a menu number.')
    if not answer:raise ValueError('No target selected; nothing started.')
    return answer


def select_target(query, entries, flag, *, key, label, list_only=False, chooser=None):
    """Common menu/list boundary; domain catalog validation stays with its reader."""
    choices=[(key(entry),label(entry)) for entry in entries]
    if not choices:raise ValueError('No configured targets are available.')
    identities=[identity for identity,_ in choices]
    if any(not isinstance(identity,str) or not identity for identity in identities):
        raise ValueError('Target identities must be nonempty names.')
    if len(set(identities))!=len(identities):raise ValueError('Duplicate target identities in catalog.')
    if any(not isinstance(text,str) or not text.strip() for _,text in choices):
        raise ValueError('Targets require readable names.')
    if list_only:
        print(format_choices(choices))
        return None
    return (chooser or choose)(query,choices,flag)
