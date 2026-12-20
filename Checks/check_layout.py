"""Independent checks of the baker/shader layout math. Does not compile Unity assets."""
import math, random, struct
rng = random.Random(1978)
for limit in (64,128,256,512,1024):
    for n in range(1,limit*3+2):
        chunks=[]
        for start in range(0,n,limit):
            count=min(limit,n-start)
            cap=min(limit,max(4,1<<(count-1).bit_length()))
            assert cap>=count and cap%4==0
            near=set(range(count)); mid=set(range(0,count,2)); far=set(range(0,count,4))
            assert far<=mid<=near
            assert len(mid)==math.ceil(count/2) and len(far)==math.ceil(count/4)
            assert max(range(0,cap,4))<cap
            chunks.append(count)
        assert sum(chunks)==n
for x in range(-1000,1001):
    region=x//16
    local=x-region*16
    assert 0<=local<16
    for size in (.25,2,4,32):
        origin=region*16*size; pivot=(x+.5)*size
        assert math.floor((pivot-origin)/size)==local
for row in range(256):
    assert math.floor((row/255)*255+.5)==row
for seg in (1,2,3):
    indices=[]
    for j in range(seg-1):
        a=2*j; indices += [a,a+2,a+1,a+1,a+2,a+3]
    tip=seg*2; indices += [tip-2,tip,tip-1]
    assert len(indices)==(2*seg-1)*3 and max(indices)==tip and min(indices)==0
# Bounds: shader wind + lean + flutter <= 1 blade height, plus half width.
for _ in range(10000):
    tile=rng.uniform(.25,32); vertical=rng.uniform(.25,32); h=rng.uniform(.01,4); width=rng.uniform(.01,1)
    quant=lambda x:struct.unpack('e',struct.pack('e',x))[0]
    x=quant(rng.uniform(-tile/2,tile/2)); y=quant(rng.uniform(-vertical/2,vertical/2)); qh=quant(h)
    t=rng.random(); dx=qh*t*t*rng.uniform(-1,1)+width/2*rng.uniform(-1,1)*(1-t*t)
    assert abs(x+dx)<=tile/2+h+width/2+.02
    assert -vertical/2-.02<=y+qh*t<=vertical/2+h+.02
print('PASS: capacity/overflow, nested LOD indices, negative cells, row decode, topology counts, conservative bounds')
