
module main (
	A0,
	A1,
	Y0,
	Y1);

input bit A0;
input bit A1;
output bit Y0;
output bit Y1;
wire G1$o0;
wire G1$o1;
wire G2;

assign G1$o0 = A1 ^ A1 ^ A0;
assign G1$o1 = (A1 & A1) | (A0 & (A1 ^ A1));
assign G2 = G1$o0 ^ A0;
assign Y0 = G1$o1;
assign Y1 = G2;



endmodule
