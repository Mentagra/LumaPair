using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Media;

namespace LumaPair
{
    internal static partial class Tests
    {
        // Read the same bitmap a phone would see. None of the decoder's
        // constants, traversal, format words or parity arithmetic come from
        // the encoder. The example fragments are synthetic and stay offline.
        internal static void PairingQrTests()
        {
            const string fragment="0123456789abcdef0123456789abcdef";
            foreach (var message in new[] {
                "http://192.168.42.8:47211/#"+fragment,
                "http://10.0.0.1:1024/#"+new string('0',32),
                "http://172.31.255.254:65535/#"+new string('f',32),
                "http://192.168.254.253:59102/#fedcba98765432100123456789abcdef",
                "A", new string('~',77), new string('!',78)
            }) {
                var bitmap=PairingQr.Image(message);
                Expect(bitmap.IsFrozen && bitmap.PixelWidth==41 && bitmap.PixelHeight==41 &&
                    bitmap.Format==PixelFormats.Gray8,"phone QR bitmap dimensions and grayscale");
                var pixels=new byte[41*41];
                bitmap.CopyPixels(pixels,41,0);
                var modules=new bool[33,33];
                bool monochrome=true, quiet=true;
                for (int y=0;y<41;y++) {
                    for (int x=0;x<41;x++) {
                        byte pixel=pixels[y*41+x];
                        if (pixel!=0 && pixel!=255) monochrome=false;
                        if (x<4 || y<4 || x>36 || y>36) {
                            if (pixel!=255) quiet=false;
                        } else modules[x-4,y-4]=pixel==0;
                    }
                }
                Expect(monochrome && quiet,"phone QR four-module white margin");
                Expect(DecodePairingQr(modules)==message,"phone QR byte-mode readback including fragment");
            }

            foreach (string bad in new[] { null, "", " ", "a\r", "a\n", "a\0", "a\u007f", "é", new string('x',79) }) {
                bool rejected=false;
                try { PairingQr.Modules(bad); }
                catch (ArgumentException) { rejected=true; }
                Expect(rejected,"phone QR rejects non-printable, non-ASCII or oversized input");
            }
        }

        static string DecodePairingQr(bool[,] pixels)
        {
            var reserved=new bool[33,33];
            bool fixedPatterns=true;
            Action<int,int,bool> fixedCell=(x,y,value)=>{
                if (reserved[x,y] || pixels[x,y]!=value) fixedPatterns=false;
                reserved[x,y]=true;
            };
            string[] finder={
                "11111110", "10000010", "10111010", "10111010",
                "10111010", "10000010", "11111110", "00000000"
            };
            for (int y=0;y<8;y++)
                for (int x=0;x<8;x++) {
                    bool dark=finder[y][x]=='1';
                    fixedCell(x,y,dark);
                    fixedCell(32-x,y,dark);
                    fixedCell(x,32-y,dark);
                }
            string[] alignment={"11111","10001","10101","10001","11111"};
            for (int y=0;y<5;y++)
                for (int x=0;x<5;x++) fixedCell(24+x,24+y,alignment[y][x]=='1');
            for (int i=8;i<=24;i++) {
                fixedCell(6,i,i%2==0);
                fixedCell(i,6,i%2==0);
            }
            fixedCell(8,25,true);
            Expect(fixedPatterns,"phone QR finder patterns, separators, timing, alignment and fixed dark cell");

            // Read the two 15-bit format strips most significant bit first.
            // Use the published level L words, indexed by the data mask.
            Func<int,int,int> formatCell=(x,y)=>{
                if (reserved[x,y]) throw new InvalidOperationException("Overlapping QR fixtures");
                reserved[x,y]=true;
                return pixels[x,y] ? 1 : 0;
            };
            int top=0, outer=0;
            foreach (int x in new[]{0,1,2,3,4,5,7,8}) top=2*top+formatCell(x,8);
            foreach (int y in new[]{7,5,4,3,2,1,0}) top=2*top+formatCell(8,y);
            for (int y=32;y>=26;y--) outer=2*outer+formatCell(8,y);
            for (int x=25;x<=32;x++) outer=2*outer+formatCell(x,8);
            int[] formats={0x77c4,0x72f3,0x7daa,0x789d,0x662f,0x6318,0x6c41,0x6976};
            int mask=Array.IndexOf(formats,top);
            Expect(top==outer && mask>=0,"phone QR both format words identify the same level L mask");

            var bits=new List<bool>(807);
            int[] rightEdges={32,30,28,26,24,22,20,18,16,14,12,10,8,5,3,1};
            for (int stripe=0;stripe<rightEdges.Length;stripe++) {
                for (int offset=0;offset<66;offset++) {
                    int y=stripe%2==0 ? 32-offset/2 : offset/2;
                    int x=rightEdges[stripe]-offset%2;
                    if (!reserved[x,y]) bits.Add(pixels[x,y]!=PairingMask(mask,x,y));
                }
            }
            Expect(bits.Count==807 && PairingField(bits,800,7)==0,"phone QR seven unmasked remainder bits");
            var block=new int[100];
            for (int i=0;i<block.Length;i++) block[i]=PairingField(bits,i*8,8);
            Expect(PairingParity(block),"phone QR 80 data and 20 Reed-Solomon parity codewords");
            int length=PairingField(bits,4,8);
            Expect(PairingField(bits,0,4)==4 && length>0 && length<=78,"phone QR byte mode and length");
            var payload=new byte[length];
            for (int i=0;i<length;i++) payload[i]=(byte)PairingField(bits,12+i*8,8);
            Expect(PairingField(bits,12+8*length,4)==0,"phone QR terminator");
            bool pads=true;
            for (int i=length+2;i<80;i++) if (block[i]!=((i-length)%2==0 ? 0xec : 0x11)) pads=false;
            Expect(pads,"phone QR alternating pad codewords");

            // The syndrome test must actually reject corruption in either part.
            block[1]^=1;
            Expect(!PairingParity(block),"phone QR corrupted data symbol");
            block[1]^=1;
            block[99]^=128;
            Expect(!PairingParity(block),"phone QR corrupted parity symbol");
            return Encoding.ASCII.GetString(payload);
        }

        static int PairingField(List<bool> bits, int start, int count)
        {
            int value=0;
            for (int i=0;i<count;i++) value=value*2+(bits[start+i] ? 1 : 0);
            return value;
        }

        static bool PairingMask(int mask, int x, int y)
        {
            switch (mask) {
                case 0: return (x&1)==(y&1);
                case 1: return (y&1)==0;
                case 2: return x%3==0;
                case 3: return x%3==(3-y%3)%3;
                case 4: return (x%6<3)==(y%4<2);
                case 5: return x*y%6==0;
                case 6: return x*y%6<3;
                case 7: return ((x&1)!=(y&1))==(x*y%3==1);
                default: throw new ArgumentOutOfRangeException("mask");
            }
        }

        // Evaluate the received codeword polynomial at the twenty QR roots
        // using exponent tables. The encoder's generator is never constructed.
        static bool PairingParity(int[] symbols)
        {
            int[] power=new int[255], log=new int[256];
            int element=1;
            for (int i=0;i<255;i++) {
                power[i]=element;
                log[element]=i;
                element=element<128 ? element*2 : (element*2)^0x11d;
            }
            for (int root=0;root<20;root++) {
                int remainder=0;
                foreach (int symbol in symbols)
                    remainder=symbol^(remainder==0 ? 0 : power[(log[remainder]+root)%255]);
                if (remainder!=0) return false;
            }
            return true;
        }
    }
}
