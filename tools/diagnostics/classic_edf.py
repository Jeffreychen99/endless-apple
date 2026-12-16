"""Byte-preserving classic EDF diagnostic codec. Not the current EDS dialog format.
No text stripping, implicit newline conversion or silent character replacement.
"""
def _swap(data,multiple):
    start=0
    for end in range(len(data)+1):
        if end<len(data) and data[end]%multiple==0:continue
        data[start:end]=data[start:end][::-1];start=end+1

def encode_line(text,curse_filter=False):
    data=bytearray(text.encode('latin-1',errors='strict'))
    if any(b in (10,13) for b in data):raise ValueError('Embedded line separator')
    if not curse_filter:_swap(data,7)
    n=(len(data)+1)//2;out=bytearray(len(data));out[::2]=data[:n];out[1::2]=data[n:][::-1]
    return bytes(out)

def decode_line(encoded,curse_filter=False):
    if any(b in (10,13) for b in encoded):raise ValueError('Embedded line separator')
    data=bytearray(encoded[::2]+encoded[1::2][::-1])
    if not curse_filter:_swap(data,7)
    return data.decode('latin-1')
