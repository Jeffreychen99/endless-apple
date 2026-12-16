"""Runtime representability checks, not arbitrary automation work budgets."""
import threading


def valid_duration(value,*,scale=1,allow_zero=False):
    if type(value) is not int or value<(0 if allow_zero else 1):return False
    # Thread waits/timers have a platform limit even though Python ints do not.
    return value<=threading.TIMEOUT_MAX//scale
